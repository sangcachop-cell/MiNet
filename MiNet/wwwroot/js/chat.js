(() => {
    'use strict';
    const root = document.querySelector('[data-chat-root]');
    if (!root || root.dataset.initialized) return;
    root.dataset.initialized = 'true';
    const $ = id => root.querySelector('#' + id);
    const boot = JSON.parse($('chat-bootstrap').textContent);
    const userId = boot.currentUserId;
    let room = boot.conversation;
    const roomId = room?.id;
    const summaries = new Map(boot.page.items.map(c => [c.id, c]));
    const summaryVersions = new Map();
    const summaryCache = new Map(summaries), messageCache = new Map();
    const fieldVersions = new Map(), summaryRequests = new Map(), removalVersions = new Map();
    const reconciling = new Set();
    let fieldVersion = 0;
    const removedSummaries = new Set();
    const messages = new Map();
    const typing = new Map();
    let connection, connected = false, connecting = false, sending = false, removed = false;
    let recovering = false, historyReady = false, roomJoined = false, joining = null, connectionVersion = 0, recovery = null, coveredId = boot.messages.latestMessageId || 0;
    let older = boot.messages.hasMore, loadingOlder = false;
    let cutoff = null, atLatest = true, laidOutMax = 0, readAck = room?.lastReadMessageId || 0;
    let pendingRead = 0, reading = false, layoutVersion = 0, eventVersion = 0;
    let queryVersion = 0, query = '', nextSkip = boot.page.items.length, more = boot.page.hasMore;
    let msgSearchQuery = '', msgSearchResults = null, msgSearchVersion = 0, msgSearchTimer;
    let selectedFile = null, uploadedUrl = null, friends = [], pickerMode = 'create';
    let modalResolve = null;
    const setUnreadTotal = value => { const n = Number(value) || 0; $('chat-total').textContent = n > 0 ? String(n) : ''; };
    let searchTimer, typingTimer, lastTyping = 0;
    const csrf = $('chat-csrf').querySelector('input').value;
    const draftKey = 'minet:chat:draft:' + userId + ':' + roomId;
    const maxId = () => Math.max(0, ...messages.keys());
    const shownMax = () => Math.max(0, ...[...messages.keys()].filter(id => cutoff == null || id <= cutoff));
    const callDialog = document.getElementById?.('minet-call-dialog');
    let callLayoutPending = !!callDialog?.open;
    const visible = () => !!room && !removed && document.visibilityState === 'visible' && document.hasFocus() && !document.querySelector('dialog[open]');
    const canRead = () => visible() && msgSearchResults == null && !callLayoutPending && connected && roomJoined && historyReady && !recovering && atLatest && cutoff == null && laidOutMax === maxId();
    const media = value => {
        if (!value) return null;
        try {
            const url = new URL(value.startsWith('/') || /^https?:/i.test(value) ? value : '/' + value, location.origin);
            return /^https?:$/.test(url.protocol) ? url.href : null;
        } catch (_) { return null; }
    };
    function node(tag, text, className) {
        const value = document.createElement(tag);
        if (text != null) value.textContent = text;
        if (className) value.className = className;
        return value;
    }
    function action(text, handler) {
        const button = node('button', text); button.type = 'button';
        button.addEventListener('click', () => Promise.resolve().then(handler).catch(error));
        return button;
    }
    function error(value) {
        $('chat-error').hidden = false;
        $('chat-error').textContent = typeof value === 'string' ? value : 'Chat is unavailable. Your draft is kept. Check your connection and retry.';
    }
    async function request(url, options = {}) {
        const response = await fetch(url, { credentials: 'same-origin', cache: 'no-store', ...options });
        if (response.redirected) throw new Error('Your session has expired. Sign in and try again.');
        if (!response.ok) {
            let message = 'The chat request failed. Please retry.';
            if ((response.headers.get('content-type') || '').includes('json')) {
                const body = await response.json(); message = body.message || body.detail || message;
            }
            throw new Error(message);
        }
        return response.json();
    }
    async function invoke(method, ...args) {
        if (!connected) throw new Error('Chat is offline. Reconnect and retry.');
        return connection.invoke(method, ...args);
    }
    const snapshot = id => ({ ...(fieldVersions.get(id) || {}) });
    const messageSignature = m => m ? JSON.stringify([m.id, m.content, m.fileUrl, !!m.isDeleted, m.dateEdited || null, m.senderId, m.senderName, m.senderProfilePicture, m.type, !!m.isDeletedUser]) : '';
    function fields(value) {
        return {
            title: JSON.stringify([value.title, value.isGroup]), mute: String(!!value.isMuted),
            membership: JSON.stringify([value.myRole, value.members.map(m => [m.userId, m.name, m.userName, m.profilePictureUrl, !!m.isDeleted, m.joinedDate, m.role])]),
            read: JSON.stringify([value.unreadCount, value.lastReadMessageId, value.lastReadAt, value.members.map(m => [m.userId, m.lastReadMessageId, m.lastReadAt])]),
            presence: JSON.stringify(value.members.map(m => [m.userId, !!m.isOnline])), message: messageSignature(value.lastMessage)
        };
    }
    function rememberMessage(value, preferIncomingOnTie = false) {
        const previous = messageCache.get(value.id);
        let next = { ...value };
        if (previous?.isDeleted) next = previous;
        else if (!value.isDeleted && previous) {
            const oldTime = Date.parse(previous.dateEdited) || 0, incomingTime = Date.parse(value.dateEdited) || 0;
            if (oldTime > incomingTime || (oldTime === incomingTime && !preferIncomingOnTie)) next = previous;
        }
        // Tombstones defeat edit timestamps and never retain attachment URLs/content.
        if (next.isDeleted) next = { ...next, content: '', fileUrl: null };
        messageCache.set(next.id, next);
        return next;
    }
    function scheduleReconcile(id) {
        if (removedSummaries.has(id) || reconciling.has(id)) return;
        reconciling.add(id);
        const removal = removalVersions.get(id);
        setTimeout(() => {
            if (removalVersions.get(id) !== removal || removedSummaries.has(id)) { reconciling.delete(id); return; }
            // Exactly one authoritative read; conflicts in it cannot recursively refetch.
            loadSummary(id, false).catch(() => {}).finally(() => reconciling.delete(id));
        }, 0);
    }
    function upsertSummary(value, baseline = null, reconcile = true) {
        if (removedSummaries.has(value.id)) return;
        const previous = summaryCache.get(value.id) || (room?.id === value.id ? room : null);
        const before = previous ? fields(previous) : {}, incoming = fields(value), clocks = fieldVersions.get(value.id) || {};
        let conflict = false;
        const keep = group => {
            const changed = !!previous && baseline != null && (clocks[group] || 0) !== (baseline[group] || 0);
            if (changed && before[group] !== incoming[group]) conflict = true;
            return changed;
        };
        let last = value.lastMessage;
        if (last) {
            const old = messageCache.get(last.id);
            const tie = old && !old.isDeleted && !last.isDeleted && (Date.parse(old.dateEdited) || 0) === (Date.parse(last.dateEdited) || 0) && messageSignature(old) !== messageSignature(last);
            conflict = conflict || tie;
            const crossedMessage = baseline != null && (clocks.message || 0) !== (baseline.message || 0);
            last = rememberMessage(last, !reconcile && !crossedMessage);
        }
        let next = { ...value, lastMessage: last, members: value.members.map(m => ({ ...m })) };
        if (previous) {
            const membership = keep('membership'), presence = keep('presence');
            const read = keep('read') || (previous.lastReadMessageId || 0) > (value.lastReadMessageId || 0) || (previous.lastMessage?.id || 0) > (value.lastMessage?.id || 0);
            if ((previous.lastMessage?.id || 0) > (last?.id || 0)) next.lastMessage = previous.lastMessage;
            next.members = (membership ? previous.members : value.members).map(member => {
                const old = previous.members.find(m => m.userId === member.userId);
                if (!old) return { ...member };
                const useRead = read || (old.lastReadMessageId || 0) > (member.lastReadMessageId || 0);
                return { ...member, lastReadMessageId: useRead ? old.lastReadMessageId : member.lastReadMessageId,
                    lastReadAt: useRead ? old.lastReadAt : member.lastReadAt, isOnline: presence ? old.isOnline : member.isOnline };
            });
            if (membership) next.myRole = previous.myRole;
            if (keep('title')) { next.title = previous.title; next.isGroup = previous.isGroup; }
            if (keep('mute')) next.isMuted = previous.isMuted;
            if (read) { next.lastReadMessageId = previous.lastReadMessageId; next.lastReadAt = previous.lastReadAt; next.unreadCount = previous.unreadCount; }
        }
        const after = fields(next);
        Object.keys(after).forEach(group => { if (before[group] !== after[group]) clocks[group] = ++fieldVersion; });
        fieldVersions.set(next.id, clocks);
        summaryCache.set(next.id, next); summaries.set(next.id, next);
        if (roomId === next.id) {
            room = next; readAck = Math.max(readAck, next.lastReadMessageId || 0);
            if (next.lastMessage && messages.has(next.lastMessage.id)) messages.set(next.lastMessage.id, next.lastMessage);
            renderHeader();
        }
        if (conflict && reconcile) scheduleReconcile(next.id);
        return next;
    }
    async function loadSummary(id, reconcile = true) {
        const baseline = snapshot(id), removal = removalVersions.get(id), token = (summaryRequests.get(id) || 0) + 1;
        summaryRequests.set(id, token);
        const value = await request('/Chat/Summary?id=' + id);
        if (summaryRequests.get(id) !== token || removalVersions.get(id) !== removal || removedSummaries.has(id)) return;
        const next = upsertSummary(value, baseline, reconcile); renderSidebar(); if (room && !removed) renderMessages(); return next;
    }
    async function mutateSummary(method, id, ...args) {
        const baseline = snapshot(id), removal = removalVersions.get(id);
        const value = await invoke(method, id, ...args);
        if (removalVersions.get(id) !== removal || removedSummaries.has(id)) return;
        return upsertSummary(value, baseline);
    }
    function title(value) { return value.isGroup ? value.title || 'Group conversation' : value.members.find(m => m.userId !== userId)?.name || 'User unavailable'; }
    function preview(message) {
        if (!message) return 'No messages yet';
        if (message.isDeleted) return 'Message deleted';
        return message.content || (message.type === 1 ? 'Image attachment' : message.type === 2 ? 'File attachment' : '');
    }
    function renderSidebar() {
        const list = $('chat-conversations'); list.replaceChildren();
        const values = [...summaries.values()].filter(c => !query || ((c.title || '') + ' ' + c.members.filter(m => !m.isDeleted).map(m => m.name + ' ' + (m.userName || '')).join(' ')).toLowerCase().includes(query.toLowerCase()));
        values.sort((a, b) => String(b.updatedAt || b.dateCreated).localeCompare(String(a.updatedAt || a.dateCreated)) || b.id - a.id);
        values.forEach(c => {
            const link = node('a', null, 'chat-conversation' + (c.id === roomId ? ' selected' : ''));
            link.href = '/Chat/Message/' + c.id;
            const other = c.members.find(m => m.userId !== userId);
            const image = node('img'); image.alt = ''; image.src = media(other?.profilePictureUrl) || '/images/avatar/user.png';
            const info = node('span'); info.append(node('strong', title(c)), node('small', (c.isMuted ? 'Muted · ' : '') + (c.lastMessage?.senderId === userId ? 'You: ' : c.isGroup && c.lastMessage && c.lastMessage.type !== 3 ? c.lastMessage.senderName + ': ' : '') + preview(c.lastMessage)));
            link.append(image, info, node('span', c.unreadCount > 0 ? c.unreadCount : '', 'chat-badge'));
            list.append(link);
        });
        if (!values.length) list.append(node('p', 'No conversations found. Choose New message to start.', 'chat-heading'));
        $('chat-more').hidden = !more;
    }
    function openActionModal({ title: heading, message = '', inputLabel = '', inputValue = '', maxLength = 4000, confirmText = 'Confirm', promptMode = false }) {
        return new Promise(resolve => {
            const dialog = $('chat-modal');
            if (dialog.open) finishModal(null);
            modalResolve = resolve;
            $('chat-modal-title').textContent = heading;
            $('chat-modal-message').textContent = message;
            $('chat-modal-message').hidden = !message;
            $('chat-modal-input-wrap').hidden = !promptMode;
            $('chat-modal-label').textContent = inputLabel;
            const input = $('chat-modal-input');
            input.value = inputValue;
            input.maxLength = maxLength;
            $('chat-modal-error').textContent = '';
            $('chat-modal-error').hidden = true;
            $('chat-modal-confirm').textContent = confirmText;
            dialog.dataset.mode = promptMode ? 'prompt' : 'confirm';
            openDialog(dialog);
            if (promptMode) { input.focus(); input.select(); }
        });
    }
    const openConfirmModal = (heading, message, confirmText = 'Confirm') => openActionModal({ title: heading, message, confirmText, promptMode: false });
    const openPromptModal = (heading, inputLabel, inputValue, maxLength, confirmText = 'Save') => openActionModal({ title: heading, inputLabel, inputValue, maxLength, confirmText, promptMode: true });
    function finishModal(value) {
        const resolve = modalResolve;
        modalResolve = null;
        if ($('chat-modal').open) $('chat-modal').close();
        if (resolve) resolve(value);
    }
    async function runMessageSearch(raw) {
        if (!room) return;
        msgSearchQuery = (raw || '').trim();
        const clearBtn = $('chat-msg-search-clear');
        const banner = $('chat-search-banner');
        if (clearBtn) clearBtn.hidden = !msgSearchQuery;
        if (!msgSearchQuery) {
            msgSearchResults = null;
            if (banner) banner.hidden = true;
            renderMessages();
            return;
        }
        const token = ++msgSearchVersion;
        try {
            const page = await request('/Chat/History?' + new URLSearchParams({ id: roomId, q: msgSearchQuery }));
            if (token !== msgSearchVersion) return;
            msgSearchResults = page.items || [];
            if (banner) {
                banner.hidden = false;
                $('chat-search-status').textContent = msgSearchResults.length
                    ? `Showing ${msgSearchResults.length} matching message${msgSearchResults.length === 1 ? '' : 's'} for "${msgSearchQuery}"`
                    : `No messages matching "${msgSearchQuery}"`;
            }
            renderMessages();
        } catch (e) {
            if (token === msgSearchVersion) error(e.message);
        }
    }
    async function loadConversations(loadMore = false) {
        const token = ++queryVersion, version = eventVersion, search = query;
        const baselines = new Map([...summaryCache.keys()].map(id => [id, snapshot(id)]));
        const skip = loadMore ? nextSkip : 0;
        const page = await request('/Chat/Conversations?' + new URLSearchParams({ skip, q: search }));
        if (token !== queryVersion) return;
        const live = [...summaries.values()].filter(c => (summaryVersions.get(c.id) || 0) > version);
        if (!loadMore) summaries.clear();
        page.items.filter(c => !removedSummaries.has(c.id)).forEach(value => upsertSummary(value, baselines.get(value.id) || {}));
        live.forEach(value => { if (!summaries.has(value.id)) summaries.set(value.id, summaryCache.get(value.id)); });
        nextSkip = skip + page.items.length; more = page.hasMore && page.items.length > 0;
        if (eventVersion === version) setUnreadTotal(page.totalUnreadCount);
        renderSidebar();
    }
    function renderHeader() {
        if (!room) return;
        $('chat-title').textContent = title(room);
        const other = room.members.find(m => m.userId !== userId);
        $('chat-presence').textContent = room.isGroup ? room.members.length + ' members' : other?.isDeleted ? 'Account unavailable' : other?.isOnline ? 'Online' : 'Offline';
        $('chat-mute').textContent = room.isMuted ? 'Unmute' : 'Mute';
        if ($('chat-member-dialog').open) renderMembers();
    }
    function seen(message) {
        const others = room.members.filter(m => m.userId !== userId && !m.isDeleted);
        const count = others.filter(m => (m.lastReadMessageId || 0) >= message.id).length;
        return count ? room.isGroup ? 'Seen by ' + count + ' of ' + others.length : 'Seen' : 'Sent';
    }
    function renderMessage(message) {
        const mine = message.senderId === userId;
        const item = node('article', null, 'chat-message' + (mine ? ' mine' : '') + (message.type === 3 || message.type === 4 ? ' system' : ''));
        item.dataset.messageId = message.id;
        if (room.isGroup && !mine && message.type !== 3 && message.type !== 4) {
            const sender = node(message.senderId && !message.isDeletedUser ? 'a' : 'span', message.senderName);
            if (sender.tagName === 'A') sender.href = '/Users/Details?userId=' + message.senderId;
            item.append(sender);
        }
        const bubble = node('div', null, 'chat-bubble');
        const url = media(message.fileUrl);
        if (!message.isDeleted && message.type === 1 && url) {
            const button = action('', () => openImage(url)); button.className = 'chat-image';
            const image = node('img'); image.src = url; image.alt = 'Image attachment'; image.width = 240; image.height = 180;
            button.append(image); bubble.append(button);
        }
        if (!message.isDeleted && message.type === 2 && url) {
            const link = node('a', 'Download ' + (url.split('/').pop() || 'attachment')); link.href = url; link.download = ''; link.rel = 'noopener'; bubble.append(link);
        }
        bubble.append(node('p', message.isDeleted ? 'Message deleted' : message.content));
        const time = new Date(message.dateSent);
        bubble.append(node('small', (Number.isNaN(time.getTime()) ? '' : time.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })) + (message.dateEdited ? ' · Edited' : '')));
        if (mine && !message.isDeleted && message.type !== 3 && message.type !== 4) {
            const receipt = node('small', seen(message)); receipt.dataset.receipt = message.id; bubble.append(receipt);
            const actions = node('div', null, 'chat-message-actions');
            if (message.type === 0) actions.append(action('Edit', async () => {
                const content = await openPromptModal('Edit message', 'Message text', message.content, 4000, 'Save');
                if (content == null || content.trim() === message.content) return;
                if (!content.trim() || content.trim().length > 4000) { error('Enter 1 to 4,000 characters.'); return; }
                mergeMessages([await invoke('EditMessage', message.id, content.trim())]); renderMessages();
            }));
            actions.append(action('Delete', async () => {
                if (!await openConfirmModal('Delete message', 'Delete this message for everyone?', 'Delete')) return;
                mergeMessages([await invoke('DeleteMessage', message.id)]); renderMessages();
            }));
            bubble.append(actions);
        }
        item.append(bubble); return item;
    }
    function mergeMessages(items) {
        items.forEach(value => {
            if (value.conversationId !== roomId) return;
            const next = rememberMessage(value);
            messages.set(next.id, next);
            const current = summaryCache.get(next.conversationId);
            if (current && (current.lastMessage?.id || 0) <= next.id) upsertSummary({ ...current, lastMessage: next });
        });
    }
    function renderMessages() {
        if (!room) return;
        const list = $('chat-messages');
        const listTop = list.getBoundingClientRect().top;
        const anchor = [...list.children].find(n => n.getBoundingClientRect().bottom > listTop);
        const anchorId = anchor?.dataset.messageId, anchorTop = anchor?.getBoundingClientRect().top;
        const wasLatest = atLatest && cutoff == null;
        const values = msgSearchResults != null
            ? [...msgSearchResults].sort((a, b) => a.id - b.id)
            : [...messages.values()].filter(m => cutoff == null || m.id <= cutoff).sort((a, b) => a.id - b.id);
        const existing = new Map([...list.children].map(n => [Number(n.dataset.messageId), n]));
        let position = list.firstElementChild;
        values.forEach(m => {
            const signature = JSON.stringify(m);
            let item = existing.get(m.id);
            if (!item || item.dataset.signature !== signature) {
                const fresh = renderMessage(m); fresh.dataset.signature = signature;
                if (item) {
                    const wasPosition = position === item;
                    item.replaceWith(fresh);
                    if (wasPosition) position = fresh;
                }
                item = fresh;
            }
            if (item !== position) list.insertBefore(item, position);
            position = item.nextElementSibling; existing.delete(m.id);
        });
        existing.forEach(n => n.remove());
        if (wasLatest) list.scrollTop = list.scrollHeight;
        else if (anchorId && anchorTop != null) {
            const target = list.querySelector('[data-message-id="' + anchorId + '"]');
            if (target) list.scrollTop += target.getBoundingClientRect().top - anchorTop;
        }
        $('chat-older').hidden = msgSearchResults != null || !older; $('chat-older').disabled = loadingOlder;
        $('chat-latest').hidden = msgSearchResults != null || (cutoff == null && atLatest);
        const version = ++layoutVersion, rendered = msgSearchResults == null ? shownMax() : laidOutMax;
        requestAnimationFrame(() => requestAnimationFrame(() => {
            if (version !== layoutVersion) return;
            if (msgSearchResults == null) laidOutMax = rendered;
            callLayoutPending = !!callDialog?.open;
            if (wasLatest && msgSearchResults == null) list.scrollTop = list.scrollHeight;
            active();
        }));
    }
    function renderReceipts() {
        root.querySelectorAll('[data-receipt]').forEach(n => {
            const message = messages.get(Number(n.dataset.receipt)); if (message) n.textContent = seen(message);
        });
    }
    function receipt(value) {
        const current = summaryCache.get(value.conversationId) || (roomId === value.conversationId ? room : null);
        if (!current) return;
        const summary = { ...current, members: current.members.map(m => ({ ...m })) };
        summaryVersions.set(value.conversationId, ++eventVersion);
        const cursor = value.lastReadMessageId || 0;
        summary.members.forEach(m => { if (m.userId === value.userId) m.lastReadMessageId = Math.max(m.lastReadMessageId || 0, cursor); });
        if (value.userId === userId) {
            summary.lastReadMessageId = Math.max(summary.lastReadMessageId || 0, cursor);
            if ((summary.lastMessage?.id || 0) <= summary.lastReadMessageId) summary.unreadCount = 0;
            if (value.conversationId === roomId) readAck = Math.max(readAck, cursor);
        }
        upsertSummary(summary);
        if (value.conversationId === roomId) renderReceipts();
        renderSidebar();
    }
    async function readVisible() {
        if (!canRead() || !laidOutMax || laidOutMax <= readAck) return;
        pendingRead = Math.max(pendingRead, laidOutMax);
        if (reading) return;
        reading = true;
        try {
            while (canRead() && pendingRead > readAck) {
                const target = pendingRead;
                const value = await invoke('MarkAsRead', roomId, target);
                readAck = Math.max(readAck, value.lastReadMessageId || target); receipt(value);
            }
        } catch (_) { /* The next visible frame or heartbeat retries the pending cursor. */ }
        finally { reading = false; }
    }
    async function active() {
        if (!connected || !room || removed) return;
        try { await invoke('SetActiveConversation', roomId, canRead()); } catch (_) { /* Reconnect refreshes the hint. */ }
        if (!visible()) sendTyping(false);
        readVisible();
    }
    function jumpLatest() {
        cutoff = null; atLatest = true; renderMessages(); active();
    }
    async function recover() {
        if (!room || removed || !connected || !roomJoined) return;
        if (recovery) return recovery;
        const version = connectionVersion;
        const current = () => connected && roomJoined && !removed && version === connectionVersion;
        const pending = (async () => {
            recovering = true; historyReady = false; laidOutMax = 0; updateSend(); active();
            try {
                const cachedThrough = coveredId;
                const cachedStart = messages.size ? Math.min(...messages.keys()) - 1 : 0;
                let cursor = coveredId, through = null;
                for (;;) {
                    const args = { id: roomId, afterId: cursor }; if (through != null) args.throughId = through;
                    const page = await request('/Chat/History?' + new URLSearchParams(args));
                    if (!current()) return;
                    through ??= page.latestMessageId;
                    mergeMessages(page.items); renderMessages();
                    if (!page.hasMore) { coveredId = Math.max(coveredId, through || cursor); break; }
                    const next = page.nextAfterId || page.items.at(-1)?.id || cursor;
                    if (next <= cursor) throw new Error('History could not be refreshed. Retry the connection.');
                    cursor = next;
                }
                // Refresh all cached history: edits/deletions may be older than the latest page.
                cursor = cachedStart;
                while (cursor < cachedThrough) {
                    const page = await request('/Chat/History?' + new URLSearchParams({ id: roomId, afterId: cursor, throughId: cachedThrough }));
                    if (!current()) return;
                    mergeMessages(page.items);
                    if (!page.hasMore) break;
                    const next = page.nextAfterId || page.items.at(-1)?.id || cursor;
                    if (next <= cursor) throw new Error('History could not be refreshed. Retry the connection.');
                    cursor = next;
                }
                await loadSummary(roomId);
                if (!current()) return;
                const tail = await request('/Chat/History?id=' + roomId);
                if (!current()) return;
                mergeMessages(tail.items);
                await loadConversations();
                if (!current()) return;
                historyReady = true;
            } finally {
                if (current()) {
                    recovering = false; updateSend();
                    $('chat-connection').hidden = connected && historyReady;
                    $('chat-connection').firstChild.textContent = historyReady ? '' : 'Conversation history needs refreshing. ';
                    renderMessages(); active();
                }
            }
        })();
        recovery = pending;
        try { await pending; } finally { if (recovery === pending) recovery = null; }
    }
    async function loadOlder() {
        if (loadingOlder || !older || !messages.size) return;
        loadingOlder = true; $('chat-older').disabled = true;
        try {
            const page = await request('/Chat/History?' + new URLSearchParams({ id: roomId, beforeId: Math.min(...messages.keys()) }));
            mergeMessages(page.items); older = page.hasMore && page.items.length > 0; renderMessages();
        } catch (e) { error(e.message); }
        finally { loadingOlder = false; $('chat-older').disabled = false; }
    }
    const canSend = () => connected && roomJoined && historyReady && !recovering && !removed;
    function updateSend() { if ($('chat-send')) $('chat-send').disabled = sending || !canSend() || (!$('chat-input').value.trim() && !selectedFile); }
    async function send() {
        if (sending || !canSend()) return;
        const text = $('chat-input').value.trim(); if (!text && !selectedFile) return;
        if (text.length > 4000) { error('Message cannot exceed 4,000 characters.'); return; }
        sending = true; updateSend();
        const file = selectedFile, original = $('chat-input').value, version = connectionVersion;
        try {
            if (file && !uploadedUrl) {
                const form = new FormData(); form.append('file', file);
                const result = await request('/Chat/UploadAttachment', { method: 'POST', headers: { RequestVerificationToken: csrf }, body: form });
                if (file !== selectedFile) return;
                uploadedUrl = result.url;
            }
            if (!canSend() || version !== connectionVersion) throw new Error('Chat connection changed. Your draft is kept. Retry when the room is ready.');
            const value = await invoke('SendMessage', roomId, text, uploadedUrl, file ? file.type.startsWith('image/') ? 1 : 2 : 0);
            mergeMessages([value]);
            if ($('chat-input').value === original) { $('chat-input').value = ''; saveDraft(); }
            if (selectedFile === file) clearFile();
            sendTyping(false); jumpLatest(); $('chat-error').hidden = true;
        } catch (e) { error(e.message); }
        finally { sending = false; updateSend(); }
    }
    function saveDraft() { try { sessionStorage.setItem(draftKey, $('chat-input').value); } catch (_) { /* Storage may be disabled. */ } }
    function clearFile() { selectedFile = null; uploadedUrl = null; $('chat-file').value = ''; $('chat-attachment').hidden = true; updateSend(); }
    function sendTyping(value) {
        if (!connected || !room || removed || (value && !visible())) return;
        if (value && Date.now() - lastTyping < 2000) return;
        lastTyping = value ? Date.now() : 0;
        invoke('SendTyping', roomId, value).catch(() => {});
    }
    function openDialog(dialog) { dialog.showModal(); active(); }
    function openImage(url) { $('chat-lightbox-image').src = url; $('chat-lightbox-download').href = url; openDialog($('chat-lightbox')); }
    async function openPicker(mode = 'create') {
        pickerMode = mode;
        $('chat-picker-title').textContent = mode === 'add' ? 'Add friends to group' : 'New message';
        $('chat-picker-mode').hidden = mode === 'add'; $('chat-group-title-label').hidden = mode === 'add' || $('chat-mode').value !== 'group';
        $('chat-picker-submit').textContent = mode === 'add' ? 'Add selected friends' : 'Start conversation';
        $('chat-picker-error').textContent = ''; $('chat-friend-search').value = '';
        openDialog($('chat-picker'));
        $('chat-friends').textContent = 'Loading friends…';
        try { friends = await request('/Chat/Friends'); renderFriends(); }
        catch (e) { $('chat-friends').replaceChildren(action('Retry loading friends', () => openPicker(mode))); $('chat-picker-error').textContent = e.message; }
    }
    function renderFriends() {
        const list = $('chat-friends');
        const selected = new Set([...list.querySelectorAll('input:checked')].map(n => Number(n.value)));
        list.replaceChildren();
        friends.filter(f => pickerMode !== 'add' || !room.members.some(m => m.userId === f.userId)).forEach(f => {
            const label = node('label', null, 'chat-friend');
            label.hidden = !(f.name + ' ' + (f.userName || '')).toLowerCase().includes($('chat-friend-search').value.toLowerCase());
            const input = node('input'); input.type = pickerMode === 'add' || $('chat-mode').value === 'group' ? 'checkbox' : 'radio'; input.name = 'friend'; input.value = f.userId; input.checked = selected.has(f.userId);
            label.append(input, node('span', f.name)); list.append(label);
        });
        if (!list.children.length) list.textContent = 'No friends available. Add friends first.';
    }
    function renderMembers() {
        const list = $('chat-member-list'); list.replaceChildren();
        const owner = room.myRole === 'Owner'; $('chat-owner-actions').hidden = !owner;
        room.members.forEach(member => {
            const item = node('div', null, 'chat-member'); const link = node('a', member.name + ' · ' + member.role);
            if (!member.isDeleted) link.href = '/Users/Details?userId=' + member.userId;
            item.append(link);
            if (owner && member.userId !== userId) {
                item.append(action('Remove', async () => {
                    if (!await openConfirmModal('Remove member', 'Remove ' + member.name + ' from this group?', 'Remove')) return;
                    await invoke('RemoveMember', roomId, member.userId);
                    await loadSummary(roomId); renderMembers();
                }));
                if (!member.isDeleted) item.append(action('Make owner', async () => {
                    if (!await openConfirmModal('Transfer ownership', 'Transfer group ownership to ' + member.name + '?', 'Transfer')) return;
                    await mutateSummary('TransferOwnership', roomId, member.userId); renderMembers();
                }));
            }
            list.append(item);
        });
    }
    async function start() {
        if (!window.signalR) { error('Chat could not load. Reload the page to retry.'); return; }
        if (connecting || connected) return;
        const attempt = {}, version = connectionVersion;
        connecting = attempt;
        try {
            await connection.start();
            if (connecting !== attempt || version !== connectionVersion) return;
            await joined();
        } catch (_) {
            if (connecting === attempt && version === connectionVersion) {
                status(false); error('Could not connect to chat. Use Retry to reconnect.');
            }
        } finally { if (connecting === attempt) connecting = false; }
    }
    function status(value) {
        connected = value;
        if (!value) {
            ++connectionVersion; connecting = false; roomJoined = false; historyReady = false; recovering = false;
            joining = null; recovery = null; laidOutMax = 0; ++layoutVersion;
            typing.clear(); if ($('chat-typing')) $('chat-typing').textContent = '';
        }
        updateSend();
        if ($('chat-connection')) {
            $('chat-connection').hidden = value && historyReady;
            $('chat-connection').firstChild.textContent = value ? 'Refreshing conversation… ' : 'Chat is offline. ';
        }
    }
    async function joined() {
        if (joining) return joining;
        const version = connectionVersion;
        const current = () => connected && !removed && version === connectionVersion;
        roomJoined = false; historyReady = false; status(true);
        const pending = (async () => {
            try {
                if (room && !removed) {
                    await invoke('JoinConversation', roomId);
                    if (!current()) return;
                    roomJoined = true;
                    await recover();
                } else await loadConversations();
                if (current()) active();
            } catch (e) { if (current()) error(e.message); }
            finally { if (current()) updateSend(); }
        })();
        joining = pending;
        try { await pending; } finally { if (joining === pending) joining = null; }
    }
    $('chat-new').addEventListener('click', () => openPicker().catch(error));
    $('chat-search').addEventListener('input', () => {
        query = $('chat-search').value.trim(); clearTimeout(searchTimer);
        searchTimer = setTimeout(() => loadConversations().catch(e => error(e.message)), 300);
    });
    $('chat-more').addEventListener('click', () => loadConversations(true).catch(e => error(e.message)));
    root.querySelectorAll('dialog').forEach(dialog => {
        dialog.querySelectorAll('[data-close]').forEach(button => button.addEventListener('click', () => dialog.close()));
        dialog.addEventListener('close', () => { active(); if (room) renderMessages(); });
    });
    if (callDialog) {
        const callVisibilityChanged = () => {
            // Keep queued reads paused until a fresh frame after the global overlay closes.
            callLayoutPending = true; laidOutMax = 0; ++layoutVersion;
            active();
            if (room && !callDialog.open) renderMessages();
        };
        callDialog.addEventListener('close', callVisibilityChanged);
        if (typeof MutationObserver === 'function') {
            new MutationObserver(callVisibilityChanged).observe(callDialog, { attributes: true, attributeFilter: ['open'] });
        }
    }
    $('chat-modal-cancel').addEventListener('click', () => finishModal(null));
    $('chat-modal').addEventListener('close', () => {
        if (modalResolve) { const r = modalResolve; modalResolve = null; r(null); }
    });
    $('chat-modal-form').addEventListener('submit', event => {
        event.preventDefault();
        const isPrompt = $('chat-modal').dataset.mode === 'prompt';
        if (isPrompt) {
            const val = $('chat-modal-input').value;
            if (!val.trim()) {
                $('chat-modal-error').textContent = 'Please enter a value.';
                $('chat-modal-error').hidden = false;
                return;
            }
            finishModal(val);
        } else {
            finishModal(true);
        }
    });
    $('chat-mode').addEventListener('change', () => { $('chat-group-title-label').hidden = $('chat-mode').value !== 'group'; $('chat-friends').replaceChildren(); renderFriends(); });
    $('chat-friend-search').addEventListener('input', renderFriends);
    $('chat-picker-form').addEventListener('submit', async event => {
        event.preventDefault();
        const ids = [...$('chat-friends').querySelectorAll('input:checked')].map(n => Number(n.value));
        if (!ids.length) { $('chat-picker-error').textContent = 'Choose at least one friend.'; return; }
        const button = $('chat-picker-submit'); button.disabled = true;
        try {
            if (pickerMode === 'add') { await mutateSummary('AddMembers', roomId, ids); $('chat-picker').close(); renderMembers(); }
            else {
                const group = $('chat-mode').value === 'group', form = new FormData();
                if (group && !$('chat-group-title').value.trim()) throw new Error('Enter a group title.');
                if (group) { form.append('title', $('chat-group-title').value.trim()); ids.forEach(id => form.append('memberIds', id)); }
                else form.append('targetUserId', ids[0]);
                const value = await request('/Chat/' + (group ? 'CreateGroup' : 'StartPrivateChat'), { method: 'POST', headers: { RequestVerificationToken: csrf, Accept: 'application/json' }, body: form });
                location.assign('/Chat/Message/' + value.id);
            }
        } catch (e) { $('chat-picker-error').textContent = e.message; }
        finally { button.disabled = false; }
    });
    for (const value of [...summaries.values()]) upsertSummary(value);
    if (room) {
        mergeMessages(boot.messages.items);
        try { $('chat-input').value = sessionStorage.getItem(draftKey) || ''; } catch (_) { /* Storage may be disabled. */ }
        $('chat-composer').addEventListener('submit', e => { e.preventDefault(); send(); });
        $('chat-input').addEventListener('keydown', e => { if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); send(); } });
        $('chat-input').addEventListener('input', () => { saveDraft(); updateSend(); sendTyping(!!$('chat-input').value.trim()); clearTimeout(typingTimer); typingTimer = setTimeout(() => sendTyping(false), 2500); });
        $('chat-file').addEventListener('change', () => {
            const file = $('chat-file').files[0]; if (!file) return;
            if (file.size > 10 * 1024 * 1024) { error('File exceeds the 10 MB limit.'); $('chat-file').value = ''; return; }
            selectedFile = file; uploadedUrl = null; $('chat-attachment-name').textContent = file.name; $('chat-attachment').hidden = false; updateSend();
        });
        $('chat-cancel-file').addEventListener('click', () => { if (!sending) clearFile(); });
        $('chat-older').addEventListener('click', loadOlder); $('chat-latest').addEventListener('click', jumpLatest);
        $('chat-messages').addEventListener('scroll', () => {
            if (msgSearchResults != null) return;
            const list = $('chat-messages');
            const bottom = list.scrollHeight - list.clientHeight - list.scrollTop <= 40;
            if (!bottom && atLatest && !recovering) { cutoff = shownMax(); atLatest = false; }
            else if (bottom && cutoff === maxId()) { cutoff = null; atLatest = true; }
            else if (bottom && cutoff == null) atLatest = true;
            $('chat-latest').hidden = atLatest && cutoff == null; active();
        }, { passive: true });
        $('chat-reconnect').addEventListener('click', () => connected ? (roomJoined ? recover() : joined()).catch(e => error(e.message)) : start());
        $('chat-mute').addEventListener('click', async () => { try { await mutateSummary('SetMute', roomId, !room.isMuted); renderSidebar(); } catch (e) { error(e.message); } });
        $('chat-members')?.addEventListener('click', () => { renderMembers(); openDialog($('chat-member-dialog')); });
        $('chat-add').addEventListener('click', () => { $('chat-member-dialog').close(); openPicker('add'); });
        $('chat-rename').addEventListener('click', async () => {
            const value = await openPromptModal('Rename group', 'Group title', room.title || '', 100, 'Save');
            if (value == null) return;
            if (!value.trim() || value.trim().length > 100) { error('Group title must contain 1 to 100 characters.'); return; }
            try { await mutateSummary('RenameGroup', roomId, value.trim()); renderSidebar(); } catch (e) { error(e.message); }
        });
        $('chat-leave')?.addEventListener('submit', async e => {
            if ($('chat-leave').dataset.confirmed === 'true') return;
            e.preventDefault();
            if (await openConfirmModal('Leave conversation', 'Leave this conversation?', 'Leave')) {
                $('chat-leave').dataset.confirmed = 'true';
                $('chat-leave').submit();
            }
        });
        $('chat-msg-search')?.addEventListener('input', () => {
            clearTimeout(msgSearchTimer);
            msgSearchTimer = setTimeout(() => runMessageSearch($('chat-msg-search').value), 300);
        });
        $('chat-msg-search')?.addEventListener('keydown', e => {
            if (e.key === 'Enter') { e.preventDefault(); clearTimeout(msgSearchTimer); runMessageSearch($('chat-msg-search').value); }
            if (e.key === 'Escape') { $('chat-msg-search').value = ''; runMessageSearch(''); }
        });
        $('chat-msg-search-clear')?.addEventListener('click', () => { $('chat-msg-search').value = ''; runMessageSearch(''); });
        $('chat-search-exit')?.addEventListener('click', () => { if ($('chat-msg-search')) $('chat-msg-search').value = ''; runMessageSearch(''); });
        renderHeader(); renderMessages(); updateSend();
    }
    renderSidebar();
    if (window.signalR) {
        connection = new window.signalR.HubConnectionBuilder().withUrl('/chatHub').withAutomaticReconnect().build();
        connection.onreconnecting(() => status(false)); connection.onclose(() => status(false));
        connection.onreconnected(() => { joined(); });
        ['ReceiveMessage', 'MessageUpdated', 'MessageDeleted'].forEach(name => connection.on(name, value => {
            if (removedSummaries.has(value.conversationId)) return;
            const prior = messageCache.get(value.id);
            if (prior && !prior.isDeleted && !value.isDeleted && (Date.parse(prior.dateEdited) || 0) === (Date.parse(value.dateEdited) || 0) && messageSignature(prior) !== messageSignature(value)) scheduleReconcile(value.conversationId);
            const next = rememberMessage(value);
            summaryVersions.set(value.conversationId, ++eventVersion);
            const current = summaryCache.get(value.conversationId);
            if (current && (current.lastMessage?.id || 0) <= value.id) upsertSummary({ ...current, lastMessage: next });
            if (!removed && value.conversationId === roomId) { mergeMessages([next]); renderMessages(); }
            renderSidebar();
        }));
        connection.on('ConversationUpdated', value => {
            eventVersion++;
            removedSummaries.delete(value.id);
            summaryVersions.set(value.id, eventVersion);
            const previous = summaryCache.get(value.id) || (room?.id === value.id ? room : null);
            const stale = (value.lastReadMessageId || 0) < (previous?.lastReadMessageId || 0) ||
                (value.lastMessage?.id || 0) < (previous?.lastMessage?.id || 0);
            upsertSummary(value); if (!stale) setUnreadTotal(value.totalUnreadCount);
            renderSidebar(); if (room && !removed) renderMessages();
        });
        connection.on('MessagesRead', receipt);
        connection.on('ConversationRemoved', value => {
            eventVersion++; removedSummaries.add(value.conversationId); summaries.delete(value.conversationId);
            removalVersions.set(value.conversationId, (removalVersions.get(value.conversationId) || 0) + 1);
            summaryCache.delete(value.conversationId); fieldVersions.delete(value.conversationId);
            messageCache.forEach((m, id) => { if (m.conversationId === value.conversationId) messageCache.delete(id); });
            setUnreadTotal(value.totalUnreadCount); renderSidebar();
            if (value.conversationId === roomId) { removed = true; updateSend(); error('You are no longer a member of this conversation. Return to Messages.'); }
        });
        connection.on('UserPresenceChanged', value => {
            for (const c of [...summaries.values()]) {
                upsertSummary({ ...c, members: c.members.map(m => m.userId === value.userId ? { ...m, isOnline: value.isOnline } : m) });
            }
        });
        connection.on('UserTyping', value => {
            if (value.conversationId !== roomId || value.userId === userId) return;
            if (value.isTyping) typing.set(value.userId, { name: value.userName || 'Someone', until: Date.now() + 5500 }); else typing.delete(value.userId);
        });
        start();
    } else error('Chat could not load. Reload the page to retry.');
    const heartbeat = setInterval(active, 20000);
    const typingExpiry = setInterval(() => {
        typing.forEach((value, id) => { if (value.until <= Date.now()) typing.delete(id); });
        if ($('chat-typing')) $('chat-typing').textContent = visible() && typing.size ? [...typing.values()].map(t => t.name).join(', ') + ' typing…' : '';
    }, 750);
    document.addEventListener('visibilitychange', () => {
        active();
        if (document.visibilityState !== 'visible' || !document.hasFocus()) return;
        if (room && visible()) recover().catch(e => error(e.message));
        else if (!room) loadConversations().catch(e => error(e.message));
    });
    window.addEventListener('focus', () => { active(); if (room) renderMessages(); }); window.addEventListener('blur', active);
    window.addEventListener('pagehide', event => {
        if (!event.persisted) { clearInterval(heartbeat); clearInterval(typingExpiry); }
        sendTyping(false);
        if (connection) {
            if (room) connection.invoke('SetActiveConversation', roomId, false).catch(() => {});
            status(false); connection.stop().catch(() => {});
        }
    });
    window.addEventListener('pageshow', event => {
        if (event.persisted && connection) connection.stop().catch(() => {}).finally(start);
    });
})();
