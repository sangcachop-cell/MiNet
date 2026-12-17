'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../MiNet/wwwroot/js/chat.js'), 'utf8');
const deferred = () => { let resolve; const promise = new Promise(yes => { resolve = yes; }); return { promise, resolve }; };
const message = (extra = {}) => ({ id: 100, conversationId: 42, senderId: 2, senderName: 'Peer', content: 'Original', type: 1, fileUrl: '/attachments/chat/private.png', dateSent: '2026-12-06T01:00:00', isDeleted: false, dateEdited: null, ...extra });
const summary = (extra = {}) => {
    const role = extra.myRole || 'Member';
    return { id: 42, isGroup: true, title: 'Group', myRole: role, isMuted: false, lastReadMessageId: 50, lastReadAt: '2026-12-06T00:00:00',
        dateCreated: '2026-12-05T00:00:00', updatedAt: '2026-12-06T01:00:00', unreadCount: 2, totalUnreadCount: 22, lastMessage: message(),
        members: [{ userId: 1, name: 'Me', role, lastReadMessageId: 50 }, { userId: 2, name: 'Peer', role: role === 'Owner' ? 'Member' : 'Owner', lastReadMessageId: 50 }], ...extra };
};
const page = value => ({ items: [structuredClone(value)], totalCount: 1, totalUnreadCount: value.totalUnreadCount, hasMore: false });
async function settle() { for (let n = 0; n < 6; n++) await new Promise(resolve => setImmediate(resolve)); }
function harness({ open = false, initial = summary() } = {}) {
    const elements = new Map(), hooks = new Map(), calls = [], responses = [], timers = [], entered = deferred();
    let server = structuredClone(initial), hold = null;
    class Element {
        constructor(tag = 'div') { this.tagName = tag.toUpperCase(); this.dataset = {}; this.children = []; this.handlers = new Map(); this.value = ''; this.textContent = ''; this.open = false; this.hidden = true; this.scrollHeight = 100; this.clientHeight = 100; this.scrollTop = 0; this.firstChild = { textContent: '' }; }
        addEventListener(name, fn) { this.handlers.set(name, fn); }
        append(...nodes) { nodes.forEach(n => { n.parent = this; this.children.push(n); }); }
        replaceChildren(...nodes) { this.children = []; this.append(...nodes); }
        querySelector(selector) { if (selector === 'input') return { value: 'test-csrf' }; return null; }
        querySelectorAll() { return []; }
        getBoundingClientRect() { return { top: 0, bottom: 10 }; }
        insertBefore(node, before) { node.remove(); node.parent = this; const i = this.children.indexOf(before); this.children.splice(i < 0 ? this.children.length : i, 0, node); }
        replaceWith(node) { const i = this.parent.children.indexOf(this); this.parent.children[i] = node; node.parent = this.parent; this.parent = null; }
        remove() { if (this.parent) { this.parent.children = this.parent.children.filter(n => n !== this); this.parent = null; } }
        get firstElementChild() { return this.children[0]; }
        get nextElementSibling() { return this.parent?.children[this.parent.children.indexOf(this) + 1]; }
        showModal() { this.open = true; } close() { this.open = false; }
    }
    const element = id => { if (!elements.has(id)) elements.set(id, new Element()); return elements.get(id); };
    const boot = { currentUserId: 1, conversation: open ? initial : null, page: page(initial), messages: { items: open ? [initial.lastMessage] : [], latestMessageId: 100, hasMore: false } };
    element('chat-bootstrap').textContent = JSON.stringify(boot);
    const root = new Element();
    root.querySelector = selector => selector.startsWith('#') ? element(selector.slice(1)) : null;
    const hub = { on: (name, fn) => hooks.set(name, fn), onreconnecting() {}, onreconnected() {}, onclose() {}, start: () => new Promise(() => {}), stop: async () => {},
        invoke: async (method, ...args) => { calls.push({ method, args }); if (hold === method) { hold = null; entered.resolve(); return responses.shift().promise; } return structuredClone(server); } };
    class Builder { withUrl() { return this; } withAutomaticReconnect() { return this; } build() { return hub; } }
    const window = { signalR: { HubConnectionBuilder: Builder }, addEventListener() {} };
    const context = { window, document: { querySelector: () => root, createElement: tag => new Element(tag), hasFocus: () => false, visibilityState: 'hidden', addEventListener() {} },
        fetch: async url => { calls.push({ url }); const kind = url.startsWith('/Chat/Conversations') ? 'list' : 'get'; let value;
            if (hold === kind) { hold = null; entered.resolve(); value = await responses.shift().promise; } else value = kind === 'list' ? page(server) : structuredClone(server);
            return { ok: true, headers: { get: () => 'application/json' }, json: async () => structuredClone(value) }; },
        location: { origin: 'https://minet.test' }, sessionStorage: { getItem() {}, setItem() {} }, URL, URLSearchParams, FormData, console,
        setInterval: () => 1, clearInterval() {}, setTimeout: fn => { timers.push(fn); return timers.length; }, clearTimeout() {}, requestAnimationFrame() {}, confirm: () => true, prompt: () => 'Renamed' };
    const injected = source.replace(/\}\)\(\);\s*$/, `
        connected = true;
        window.testApi = { summaries, messages,
            get: async id => { if (typeof loadSummary === 'function') return loadSummary(id); upsertSummary(await request('/Chat/Summary?id=' + id)); },
            mutate: async (method, ...args) => { if (typeof mutateSummary === 'function') return mutateSummary(method, ...args); upsertSummary(await invoke(method, ...args)); },
            list: loadConversations, merge: mergeMessages,
        };
    })();`);
    vm.runInNewContext(injected, context, { filename: 'chat.js' });
    return { api: window.testApi, calls, element,
        async flush() { timers.splice(0).forEach(fn => fn()); await settle(); assert.equal(timers.length, 0, 'reconcile cannot recursively schedule itself'); },
        hold(kind) { hold = kind; const value = deferred(); responses.push(value); return { entered: entered.promise, release: value.resolve }; },
        emit: (name, value) => hooks.get(name)(structuredClone(value)),
        set server(value) { server = structuredClone(value); } };
}
function act(h, action) {
    if (action === 'get') return h.api.get(42);
    if (action === 'list') return h.api.list();
    if (action === 'SetMute') return h.api.mutate(action, 42, true);
    if (action === 'RenameGroup') return h.api.mutate(action, 42, 'Renamed');
    return h.api.mutate(action, 42, 2);
}
for (const open of [false, true]) {
    for (const scenario of ['delete', 'edit', 'promote', 'demote', 'unread N-1']) {
        for (const action of ['get', 'list', 'SetMute', 'RenameGroup', 'TransferOwnership', 'AddMembers']) {
            test(`${open ? 'room' : 'sidebar'} ${action} immutable S0 cannot undo live ${scenario}`, async () => {
                const old = summary(scenario === 'demote' ? { myRole: 'Owner' } : {});
                const h = harness({ open, initial: old });
                const barrier = h.hold(action), pending = act(h, action); await barrier.entered;
                const live = summary({
                    ...(scenario === 'delete' ? { lastMessage: message({ isDeleted: true }) } : {}),
                    ...(scenario === 'edit' ? { lastMessage: message({ content: 'Edited live', dateEdited: '2026-12-06T01:05:00' }) } : {}),
                    ...(scenario === 'promote' ? { myRole: 'Owner', members: summary({ myRole: 'Owner' }).members } : {}),
                    ...(scenario === 'unread N-1' ? { unreadCount: 1, totalUnreadCount: 21 } : {}),
                });
                const ackFields = { ...(action === 'SetMute' ? { isMuted: true } : {}), ...(action === 'RenameGroup' ? { title: 'Renamed' } : {}) };
                h.server = { ...live, ...ackFields };
                if (scenario === 'delete') h.emit('MessageDeleted', live.lastMessage);
                if (scenario === 'edit') h.emit('MessageUpdated', live.lastMessage);
                h.emit('ConversationUpdated', live);
                assert.equal(h.api.summaries.get(42).myRole, live.myRole, 'live must be applied before releasing S0');
                barrier.release(action === 'list' ? page({ ...old, ...ackFields }) : { ...old, ...ackFields });
                await pending;
                const result = h.api.summaries.get(42);
                assert.equal(result.myRole, live.myRole);
                assert.deepEqual(Array.from(result.members, m => m.role), live.members.map(m => m.role));
                assert.equal(result.unreadCount, live.unreadCount);
                assert.equal(result.lastMessage.isDeleted, scenario === 'delete');
                if (scenario === 'delete') { assert.equal(result.lastMessage.content, ''); assert.equal(result.lastMessage.fileUrl, null); }
                if (scenario === 'edit') assert.equal(result.lastMessage.content, 'Edited live');
                if (action === 'SetMute') assert.equal(result.isMuted, true, 'unrelated events must not discard a valid mute acknowledgement');
                if (action === 'RenameGroup') assert.equal(result.title, 'Renamed');
                assert.equal(h.element('chat-total').textContent, String(live.totalUnreadCount));
                if (open && scenario === 'delete') { assert.equal(h.api.messages.get(100).isDeleted, true); assert.equal(h.api.messages.get(100).fileUrl, null); }
                if (open && scenario === 'edit') assert.equal(h.api.messages.get(100).content, 'Edited live');
                await h.flush();
                const gets = h.calls.filter(c => c.url?.startsWith('/Chat/Summary')).length;
                assert.ok(gets <= (action === 'get' ? 2 : 1), 'reconcile must be bounded');
                assert.equal(h.api.summaries.get(42).myRole, live.myRole);
            });
        }
    }
}
for (const open of [false, true]) test(`${open ? 'room' : 'sidebar'} tombstone survives later list replacement and canonicalizes attachment`, async () => {
    const h = harness({ open });
    h.emit('MessageDeleted', message({ isDeleted: true }));
    assert.equal(h.api.summaries.get(42).lastMessage.isDeleted, true);
    await h.api.list();
    const result = h.api.summaries.get(42).lastMessage;
    assert.equal(result.isDeleted, true); assert.equal(result.content, ''); assert.equal(result.fileUrl, null);
});
test('equal edit timestamps preserve accepted content then reconcile exactly once', async () => {
    const h = harness({ open: true, initial: summary({ lastMessage: message({ content: 'Accepted', dateEdited: '2026-12-06T01:05:00' }) }) });
    const authoritative = message({ content: 'Authoritative', dateEdited: '2026-12-06T01:05:00' });
    h.server = summary({ lastMessage: authoritative });
    h.emit('MessageUpdated', authoritative);
    assert.equal(h.api.messages.get(100).content, 'Accepted');
    await h.flush();
    assert.equal(h.calls.filter(c => c.url?.startsWith('/Chat/Summary')).length, 1);
    assert.equal(h.api.messages.get(100).content, 'Authoritative');
});
test('synthetic tombstone without edit timestamp defeats edited open-room history', () => {
    const h = harness({ open: true, initial: summary({ lastMessage: message({ content: 'Edited', dateEdited: '2026-12-06T01:05:00' }) }) });
    h.api.merge([message({ isDeleted: true, fileUrl: null, content: '' })]);
    const result = h.api.messages.get(100);
    assert.equal(result.isDeleted, true); assert.equal(result.content, ''); assert.equal(result.fileUrl, null);
});
test('same-scope stale mute acknowledgement keeps live state and coalesces one authoritative reconcile', async () => {
    const h = harness();
    const barrier = h.hold('SetMute'), pending = h.api.mutate('SetMute', 42, false); await barrier.entered;
    h.server = summary({ isMuted: true }); h.emit('ConversationUpdated', summary({ isMuted: true }));
    barrier.release(summary({ isMuted: false })); await pending;
    assert.equal(h.api.summaries.get(42).isMuted, true);
    await h.flush(); assert.equal(h.calls.filter(c => c.url?.startsWith('/Chat/Summary')).length, 1);
});
