'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const chatSource = fs.readFileSync(path.join(__dirname, '../../MiNet/wwwroot/js/chat.js'), 'utf8');
const callSource = fs.readFileSync(path.join(__dirname, '../../MiNet/wwwroot/js/call.js'), 'utf8');
const deferred = () => { let resolve; const promise = new Promise(yes => { resolve = yes; }); return { promise, resolve }; };
async function settle() { for (let n = 0; n < 4; n++) await new Promise(resolve => setImmediate(resolve)); }
const message = id => ({ id, conversationId: 42, senderId: 2, senderName: 'Peer', content: `Message ${id}`, type: 0, dateSent: '2026-12-06T01:00:00' });
const call = status => ({ id: 7, conversationId: 9, initiatedByUserId: 2, kind: 0, status, participants: [{ userId: 1, name: 'Me' }, { userId: 2, name: 'Peer' }] });

// Execute the actual Chat and global Call scripts together with controlled frames and hub promises.
async function harness() {
    const elements = new Map(), documentEvents = new Map(), windowEvents = new Map(), frames = [], observers = [], invocations = [];
    const history = [message(100)], hubs = new Map();
    let visible = true, focused = true, activeGate, readGate;
    const add = (events, name, fn) => { if (!events.has(name)) events.set(name, []); events.get(name).push(fn); };
    const dispatch = (events, name, event = {}) => { for (const fn of events.get(name) || []) fn(event); };
    const localDialogs = ['chat-picker', 'chat-member-dialog', 'chat-lightbox'];
    class Element {
        constructor(id = '', tag = 'div') {
            this.id = id; this.tagName = tag.toUpperCase(); this.dataset = {}; this.children = []; this.handlers = new Map();
            this.value = ''; this.textContent = ''; this.open = false; this.hidden = true; this.scrollHeight = 1000; this.clientHeight = 300; this.scrollTop = 1000;
            this.firstChild = { textContent: '' };
        }
        addEventListener(name, fn) { add(this.handlers, name, fn); }
        append(...nodes) { nodes.forEach(n => { n.parent = this; this.children.push(n); }); }
        replaceChildren(...nodes) { this.children = []; this.append(...nodes); }
        querySelector(selector) {
            if (selector === 'input') return { value: 'test-csrf' };
            const id = selector.match(/^\[data-message-id="(\d+)"\]$/)?.[1];
            return id ? this.children.find(n => String(n.dataset.messageId) === id) : null;
        }
        querySelectorAll() { return []; }
        getBoundingClientRect() { return { top: 0, bottom: 10 }; }
        insertBefore(node, before) { node.remove(); node.parent = this; const i = this.children.indexOf(before); this.children.splice(i < 0 ? this.children.length : i, 0, node); }
        replaceWith(node) { const i = this.parent.children.indexOf(this); this.parent.children[i] = node; node.parent = this.parent; this.parent = null; }
        remove() { if (this.parent) { this.parent.children = this.parent.children.filter(n => n !== this); this.parent = null; } }
        get firstElementChild() { return this.children[0]; }
        get nextElementSibling() { return this.parent?.children[this.parent.children.indexOf(this) + 1]; }
        showModal() { this.open = true; this.changedOpen(); }
        close() { this.open = false; this.changedOpen(); dispatch(this.handlers, 'close', { target: this }); dispatch(documentEvents, 'close', { target: this }); }
        changedOpen() { for (const observer of observers) if (observer.target === this) queueMicrotask(() => observer.callback([{ target: this, attributeName: 'open' }])); }
        play() { return Promise.resolve(); }
    }
    const element = id => { if (!elements.has(id)) elements.set(id, new Element(id, id.endsWith('dialog') || localDialogs.includes(id) ? 'dialog' : 'div')); return elements.get(id); };
    const summary = () => ({ id: 42, isGroup: true, title: 'Read visibility room', myRole: 'Owner', isMuted: false, lastReadMessageId: 100,
        dateCreated: '2026-12-05T00:00:00', unreadCount: history.at(-1).id - 100, totalUnreadCount: history.at(-1).id - 100, lastMessage: history.at(-1),
        members: [{ userId: 1, name: 'Me', role: 'Owner', lastReadMessageId: 100 }, { userId: 2, name: 'Peer', role: 'Member', lastReadMessageId: 100 }] });
    element('chat-bootstrap').textContent = JSON.stringify({ currentUserId: 1, conversation: summary(), page: { items: [summary()], hasMore: false }, messages: { items: history, latestMessageId: 100, hasMore: false } });
    element('minet-call-root').dataset.currentUserId = '1';
    const root = new Element();
    root.querySelector = selector => selector.startsWith('#') ? element(selector.slice(1)) : selector === 'dialog[open]' ? localDialogs.map(element).find(d => d.open) || null : null;
    root.querySelectorAll = selector => selector === 'dialog' ? localDialogs.map(element) : [];
    const document = {
        get visibilityState() { return visible ? 'visible' : 'hidden'; }, hasFocus: () => focused,
        getElementById: element, createElement: tag => new Element('', tag), addEventListener: (name, fn) => add(documentEvents, name, fn),
        querySelector: selector => selector === '[data-chat-root]' ? root : selector === 'dialog[open]' ? [...elements.values()].find(d => d.tagName === 'DIALOG' && d.open) || null : selector.startsWith('#') ? element(selector.slice(1)) : null
    };
    class Builder {
        withUrl(url) { this.url = url; return this; }
        withAutomaticReconnect() { return this; }
        build() {
            const url = this.url, hooks = new Map();
            const hub = {
                hooks, state: 'Disconnected', on: (name, fn) => hooks.set(name, fn), onreconnecting() {}, onreconnected() {}, onclose() {},
                async start() { this.state = 'Connected'; }, async stop() { this.state = 'Disconnected'; },
                async invoke(method, ...args) {
                    invocations.push({ hub: url, method, args });
                    if (method === 'SetActiveConversation' && activeGate) { const gate = activeGate; activeGate = null; await gate.promise; }
                    if (method === 'MarkAsRead') {
                        if (readGate) { const gate = readGate; readGate = null; await gate.promise; }
                        return { conversationId: 42, userId: 1, lastReadMessageId: args[1] };
                    }
                    if (method === 'AcceptCall') return call(1);
                    if (method === 'EndCall' || method === 'DeclineCall') return call(6);
                    return undefined;
                }
            };
            hubs.set(url, hub); return hub;
        }
    }
    const window = { signalR: { HubConnectionBuilder: Builder, HubConnectionState: { Connected: 'Connected', Disconnected: 'Disconnected' } },
        RTCPeerConnection: class { constructor() { this.connectionState = 'new'; } addTrack() {} close() {} },
        location: { href: 'https://minet.test/Chat/Message/42' }, addEventListener: (name, fn) => add(windowEvents, name, fn) };
    const context = {
        window, document, URL, URLSearchParams, FormData, AbortController, console,
        location: { origin: 'https://minet.test' }, sessionStorage: { getItem() {}, setItem() {} },
        MutationObserver: class { constructor(callback) { this.callback = callback; } observe(target) { this.target = target; observers.push(this); } disconnect() { this.target = null; } },
        navigator: { mediaDevices: { getUserMedia: async () => ({ getTracks: () => [], getAudioTracks: () => [], getVideoTracks: () => [] }) } },
        MediaStream: class { getTracks() { return []; } },
        requestAnimationFrame: fn => frames.push(fn), setInterval: () => 1, clearInterval() {}, setTimeout: () => 1, clearTimeout() {},
        fetch: async url => {
            const parsed = new URL(url, 'https://minet.test');
            const value = parsed.pathname === '/Calls/IceServers' ? [] : parsed.pathname === '/Chat/Summary' ? summary() : parsed.pathname === '/Chat/Conversations'
                ? { items: [summary()], hasMore: false, totalUnreadCount: summary().totalUnreadCount }
                : { items: history.filter(m => !parsed.searchParams.has('afterId') || m.id > Number(parsed.searchParams.get('afterId'))), hasMore: false, latestMessageId: history.at(-1).id };
            return { ok: true, headers: { get: () => 'application/json' }, json: async () => structuredClone(value) };
        }
    };
    vm.createContext(context);
    vm.runInContext(callSource, context, { filename: 'call.js' });
    vm.runInContext(chatSource, context, { filename: 'chat.js' });
    const h = {
        invocations, element,
        get reads() { return invocations.filter(c => c.method === 'MarkAsRead').map(c => c.args[1]); },
        async frame() { const pending = frames.splice(0); pending.forEach(fn => fn()); await settle(); },
        async layout() { await this.frame(); await this.frame(); await this.frame(); },
        async incoming() { await hubs.get('/callHub').hooks.get('IncomingCall')(call(0)); await settle(); assert.equal(element('minet-call-dialog').open, true); },
        async accept() { dispatch(element('minet-call-accept').handlers, 'click'); await settle(); assert.equal(element('minet-call-end').textContent, 'End call'); },
        async closeCall() { dispatch(element('minet-call-end').handlers, 'click'); await settle(); assert.equal(element('minet-call-dialog').open, false); },
        receive(id) { const value = message(id); history.push(value); hubs.get('/chatHub').hooks.get('ReceiveMessage')(value); },
        holdActive() { const gate = activeGate = deferred(); return gate; },
        holdRead() { const gate = readGate = deferred(); return gate; },
        async activity() { dispatch(windowEvents, 'focus'); await settle(); },
        hide() { visible = false; dispatch(documentEvents, 'visibilitychange'); },
        blur() { focused = false; dispatch(windowEvents, 'blur'); },
        scrollAway() { const list = element('chat-messages'); list.scrollTop = 0; dispatch(list.handlers, 'scroll'); },
        async jumpLatest() { dispatch(element('chat-latest').handlers, 'click'); await this.layout(); },
        async localOverlay() { dispatch(element('chat-members').handlers, 'click'); await settle(); assert.equal(element('chat-member-dialog').open, true); },
        async closeLocal() { element('chat-member-dialog').close(); await settle(); await this.layout(); }
    };
    await settle(); await h.layout();
    assert.deepEqual(h.reads, [], 'the initial history is already acknowledged');
    return h;
}

test('incoming and active global Call overlays block reads until close and a fresh latest layout', async () => {
    const h = await harness();
    await h.incoming(); h.receive(101); await h.layout();
    assert.deepEqual(h.reads, [], 'incoming Call must keep the obscured message unread');
    assert.ok(h.invocations.some(c => c.method === 'SetActiveConversation' && c.args[1] === false), 'Call must clear the active-room hint');
    await h.accept(); h.receive(102); await h.layout();
    assert.deepEqual(h.reads, [], 'active Call must keep the obscured message unread');
    await h.closeCall();
    assert.deepEqual(h.reads, [], 'closing Call cannot read before layout');
    await h.frame(); assert.deepEqual(h.reads, [], 'one frame cannot acknowledge the tail');
    await h.layout(); assert.deepEqual(h.reads, [102], 'resume acknowledges the latest laid-out cursor once');
});

test('read work queued before incoming Call rechecks global visibility after the active hint awaits', async () => {
    const h = await harness();
    h.receive(101); await h.frame();
    const pending = h.holdActive();
    await h.frame();
    assert.deepEqual(h.reads, []);
    await h.incoming(); pending.resolve(); await settle(); await h.layout();
    assert.deepEqual(h.reads, [], 'the queued read must not pass under the incoming overlay');
    await h.closeCall(); await h.layout(); assert.deepEqual(h.reads, [101]);
});

test('an in-flight receipt cannot drain another queued cursor under Call or before close layout', async () => {
    const h = await harness(), pending = h.holdRead();
    h.receive(101); await h.layout(); assert.deepEqual(h.reads, [101]);
    h.receive(102); await h.layout(); assert.deepEqual(h.reads, [101]);
    await h.incoming(); pending.resolve(); await settle();
    assert.deepEqual(h.reads, [101], 'only the request sent before Call may finish');
    await h.accept(); h.receive(103); await h.layout();
    await h.closeCall(); assert.deepEqual(h.reads, [101]);
    await h.layout(); assert.deepEqual(h.reads, [101, 103]);
});

for (const reason of ['hidden', 'unfocused', 'not latest', 'local overlay', 'another global overlay']) {
    test(`closing Call cannot resume reads while Chat is ${reason}`, async () => {
        const h = await harness();
        if (reason === 'hidden') h.hide();
        if (reason === 'unfocused') h.blur();
        if (reason === 'not latest') h.scrollAway();
        if (reason === 'local overlay') await h.localOverlay();
        if (reason === 'another global overlay') h.element('other-dialog').showModal();
        await h.incoming(); h.receive(101); await h.layout();
        await h.accept(); h.receive(102); await h.layout();
        await h.closeCall(); await h.layout();
        assert.deepEqual(h.reads, []);
        if (reason === 'not latest') { await h.jumpLatest(); assert.deepEqual(h.reads, [102]); }
        if (reason === 'local overlay') { await h.closeLocal(); assert.deepEqual(h.reads, [102]); }
    });
}

test('ordinary latest Chat still acknowledges a new visible message', async () => {
    const h = await harness(); h.receive(101);
    assert.deepEqual(h.reads, []); await h.layout(); assert.deepEqual(h.reads, [101]);
});
