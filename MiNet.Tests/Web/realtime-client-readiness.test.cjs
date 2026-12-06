'use strict';
const nodeTest = require('node:test');
const test = (name, run) => nodeTest(name, { timeout: 2000 }, run);
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../MiNet/wwwroot/js/chat.js'), 'utf8');
const deferred = () => { let resolve, reject; const promise = new Promise((yes, no) => { resolve = yes; reject = no; }); return { promise, resolve, reject }; };
async function settle() { for (let i = 0; i < 5; i++) await new Promise(resolve => setImmediate(resolve)); }

// Run the actual client with explicit hub, history and frame barriers. Void hub
// methods return no DTO, and history respects the same cursor bounds as the API.
function harness({ startGate, joinGate, historyGate } = {}) {
    const elements = new Map(), hooks = new Map(), calls = [], requests = [], frames = [], events = new Map(), intervals = [];
    const gates = { start: startGate, join: joinGate, history: historyGate };
    let clock = 100000, focused = true, readCursor = 100, starts = 0;
    const message = { id: 100, conversationId: 42, senderId: 2, senderName: 'Peer', content: 'Read history', type: 0 };
    const history = [message];
    const summary = () => ({ id: 42, isGroup: true, title: 'Readiness', myRole: 'Owner', lastMessage: history.at(-1), lastReadMessageId: readCursor,
        unreadCount: 0, totalUnreadCount: 0, members: [{ userId: 1, name: 'Me', role: 'Owner', lastReadMessageId: readCursor }, { userId: 2, name: 'Peer', role: 'Member' }] });
    class Element {
        constructor(tag = 'div') { this.tagName = tag.toUpperCase(); this.dataset = {}; this.children = []; this.handlers = new Map(); this.value = ''; this.open = false; this.hidden = true; this.disabled = false; this.scrollHeight = 100; this.clientHeight = 100; this.scrollTop = 0; this.firstChild = { textContent: '' }; }
        addEventListener(name, fn) { this.handlers.set(name, fn); }
        append(...nodes) { for (const node of nodes) { node.parent = this; this.children.push(node); } }
        replaceChildren(...nodes) { this.children = []; this.append(...nodes); }
        querySelector(selector) { return selector === 'input' ? { value: 'test-csrf' } : null; }
        querySelectorAll() { return []; }
        getBoundingClientRect() { return { top: 0, bottom: 10 }; }
        insertBefore(node, before) { node.remove(); node.parent = this; const i = this.children.indexOf(before); this.children.splice(i < 0 ? this.children.length : i, 0, node); }
        replaceWith(node) { const i = this.parent.children.indexOf(this); this.parent.children[i] = node; node.parent = this.parent; this.parent = null; }
        remove() { if (this.parent) { this.parent.children = this.parent.children.filter(n => n !== this); this.parent = null; } }
        get firstElementChild() { return this.children[0]; }
        get nextElementSibling() { return this.parent?.children[this.parent.children.indexOf(this) + 1]; }
    }
    const element = id => { if (!elements.has(id)) elements.set(id, new Element()); return elements.get(id); };
    const root = new Element();
    root.querySelector = selector => selector.startsWith('#') ? element(selector.slice(1)) : null;
    element('chat-bootstrap').textContent = JSON.stringify({ currentUserId: 1, conversation: summary(), page: { items: [summary()], hasMore: false },
        messages: { items: history, latestMessageId: 100, hasMore: false } });
    const hub = {
        on: (name, fn) => hooks.set(name, fn), onreconnecting: fn => hooks.set('reconnecting', fn), onreconnected: fn => hooks.set('reconnected', fn), onclose: fn => hooks.set('close', fn),
        async start() { starts++; await gates.start?.promise; }, async stop() {},
        async invoke(method, ...args) {
            calls.push({ method, args });
            if (method === 'JoinConversation') { await gates.join?.promise; return; }
            if (method === 'MarkAsRead') { readCursor = Math.max(readCursor, args[1]); return { conversationId: 42, userId: 1, lastReadMessageId: readCursor }; }
            if (method === 'SendMessage') { const sent = { ...message, id: history.at(-1).id + 1, senderId: 1, content: args[1] }; history.push(sent); return structuredClone(sent); }
        }
    };
    class Builder { withUrl() { return this; } withAutomaticReconnect() { return this; } build() { return hub; } }
    const window = { signalR: { HubConnectionBuilder: Builder }, addEventListener: (name, fn) => events.set(name, fn) };
    const context = { window, document: { getElementById: () => null,
        querySelector: selector => selector === '[data-chat-root]' ? root : null, createElement: tag => new Element(tag),
        visibilityState: 'visible', hasFocus: () => focused, addEventListener() {} },
        fetch: async url => {
            requests.push(url);
            const parsed = new URL(url, 'https://minet.test'); let value;
            if (parsed.pathname === '/Chat/History') {
                await gates.history?.promise;
                const after = Number(parsed.searchParams.get('afterId') || 0), before = Number(parsed.searchParams.get('beforeId') || Infinity), through = Number(parsed.searchParams.get('throughId') || Infinity);
                value = { items: history.filter(m => m.id > after && m.id < before && m.id <= through), latestMessageId: history.at(-1).id, hasMore: false };
            } else if (parsed.pathname === '/Chat/UploadAttachment') { await gates.upload?.promise; value = { url: '/attachments/chat/test.txt' }; }
            else if (parsed.pathname === '/Chat/Summary') value = summary();
            else value = { items: [summary()], totalUnreadCount: 0, hasMore: false };
            return { ok: true, headers: { get: () => 'application/json' }, json: async () => structuredClone(value) };
        },
        location: { origin: 'https://minet.test' }, sessionStorage: { getItem() {}, setItem() {} }, URL, URLSearchParams, FormData, console,
        Date: class extends Date { static now() { return clock; } },
        setInterval: (fn, delay) => { intervals.push({ fn, delay }); return intervals.length; }, clearInterval() {},
        setTimeout: () => 1, clearTimeout() {}, requestAnimationFrame: fn => frames.push(fn) };
    vm.runInNewContext(source, context, { filename: 'chat.js', timeout: 1000 });
    return { calls, requests, element, hooks, get starts() { return starts; },
        file() { element('chat-file').files = [new File(['test'], 'test.txt', { type: 'text/plain' })]; element('chat-file').handlers.get('change')(); },
        input(text = 'Draft stays') { element('chat-input').value = text; element('chat-input').handlers.get('input')(); },
        async submit() { element('chat-composer').handlers.get('submit')({ preventDefault() {} }); await settle(); },
        async enter(options = {}) { let prevented = false; element('chat-input').handlers.get('keydown')({ key: 'Enter', shiftKey: false, isComposing: false, ...options, preventDefault() { prevented = true; } }); await settle(); return prevented; },
        async layout() { for (let n = 0; n < 4; n++) { frames.splice(0).forEach(fn => fn()); await settle(); } },
        async retry() { element('chat-reconnect').handlers.get('click')(); await settle(); },
        async reconnecting() { hooks.get('reconnecting')(); await settle(); },
        async reconnected() { hooks.get('reconnected')(); await settle(); },
        async close() { hooks.get('close')(); await settle(); },
        emit(name, value) { hooks.get(name)(structuredClone(value)); },
        hold(kind) { const gate = deferred(); gates[kind] = gate; return gate; },
        release(kind) { gates[kind]?.resolve(); gates[kind] = null; },
        async focus() { focused = true; events.get('focus')(); await settle(); },
        async blur() { focused = false; events.get('blur')(); await settle(); },
        async heartbeat(seconds) { clock += seconds * 1000; intervals.find(i => i.delay === 20000).fn(); await settle(); }
    };
}
test('Close during the initial held Join allows a new explicit start', async () => {
    const old = deferred(), h = harness({ joinGate: old }); await settle(); h.input();
    assert.equal(h.starts, 1);
    await h.close(); const fresh = h.hold('join'); await h.retry();
    assert.equal(h.starts, 2);
    old.resolve(); await settle(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    fresh.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
    assert.equal(h.element('chat-input').value, 'Draft stays');
});

test('Upload completed across reconnect keeps its draft until explicit ready retry', async () => {
    const h = harness(); await settle(); h.input('File draft'); h.file();
    const upload = h.hold('upload'); await h.submit();
    await h.reconnecting(); await h.reconnected(); await h.layout();
    upload.resolve(); await settle();
    assert.equal(sends(h).length, 0);
    assert.equal(h.element('chat-input').value, 'File draft');
    assert.equal(h.element('chat-attachment').hidden, false);
    await h.submit();
    assert.equal(sends(h).length, 1);
    assert.equal(h.requests.filter(url => url === '/Chat/UploadAttachment').length, 1);
    assert.equal(h.element('chat-input').value, '');
});

const sends = h => h.calls.filter(c => c.method === 'SendMessage');

test('Send stays disabled while Chat start is delayed', async () => {
    const gate = deferred(), h = harness({ startGate: gate });
    assert.equal(h.element('chat-send').disabled, true);
    h.input(); await settle();
    assert.equal(h.element('chat-send').disabled, true); await h.submit(); await h.enter();
    assert.equal(sends(h).length, 0);
    gate.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
    assert.equal(h.element('chat-input').value, 'Draft stays');
});

test('Send and Enter are gated until Join acknowledgement without losing the draft', async () => {
    const gate = deferred(), h = harness({ joinGate: gate }); await settle(); h.input();
    assert.equal(h.element('chat-send').disabled, true);
    await h.submit(); assert.equal(await h.enter(), true);
    assert.equal(sends(h).length, 0);
    assert.equal(h.requests.length, 0, 'history waits for the exact Join acknowledgement');
    gate.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-input').value, 'Draft stays');
    assert.equal(h.element('chat-send').disabled, false);
    await h.enter(); assert.equal(sends(h).length, 1);
    assert.equal(h.element('chat-input').value, '');
});

test('Join failure leaves Send disabled and keeps the draft until Retry rejoins', async () => {
    const gate = deferred(), h = harness({ joinGate: gate }); await settle(); h.input();
    gate.reject(new Error('Join rejected')); await settle(); await h.submit(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true);
    assert.equal(h.element('chat-input').value, 'Draft stays');
    assert.equal(sends(h).length, 0);
    h.release('join'); await h.retry(); await h.layout();
    assert.equal(h.calls.filter(c => c.method === 'JoinConversation').length, 2);
    assert.equal(h.element('chat-send').disabled, false);
    await h.submit(); assert.equal(sends(h).length, 1);
});

test('History readiness gates Send and Enter after Join completes', async () => {
    const gate = deferred(), h = harness({ historyGate: gate }); await settle(); h.input();
    assert.equal(h.element('chat-send').disabled, true);
    await h.submit(); await h.enter(); assert.equal(sends(h).length, 0);
    gate.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
});

test('History failure keeps the draft and Retry can refresh without another Join', async () => {
    const gate = deferred(), h = harness({ historyGate: gate }); await settle(); h.input();
    gate.reject(new Error('History unavailable')); await settle(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true);
    assert.equal(h.element('chat-input').value, 'Draft stays');
    assert.equal(sends(h).length, 0);
    h.release('history'); await h.retry(); await h.layout();
    assert.equal(h.calls.filter(c => c.method === 'JoinConversation').length, 1);
    assert.equal(h.element('chat-send').disabled, false);
});

test('Explicit history refresh disables the already-ready composer until completion', async () => {
    const h = harness(); await settle(); h.input();
    assert.equal(h.element('chat-send').disabled, false);
    const gate = h.hold('history'); await h.retry();
    assert.equal(h.element('chat-send').disabled, true);
    await h.enter(); assert.equal(sends(h).length, 0);
    gate.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
});

test('Reconnect requires a fresh Join and history acknowledgement before sending', async () => {
    const h = harness(); await settle(); h.input();
    await h.reconnecting(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    const join = h.hold('join'), history = h.hold('history');
    await h.reconnected(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    join.resolve(); await settle(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    history.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
    assert.equal(h.element('chat-input').value, 'Draft stays');
    await h.submit(); assert.equal(sends(h).length, 1);
});

test('A late Join from the old connection cannot unlock the new pending Join', async () => {
    const oldJoin = deferred(), h = harness({ joinGate: oldJoin }); await settle(); h.input();
    await h.reconnecting(); const freshJoin = h.hold('join'); await h.reconnected();
    oldJoin.resolve(); await settle(); await h.layout(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    assert.equal(h.requests.length, 0, 'stale Join cannot start history recovery');
    freshJoin.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
});

test('A late history response from the old connection cannot unlock a new recovery', async () => {
    const oldHistory = deferred(), h = harness({ historyGate: oldHistory }); await settle(); h.input();
    await h.reconnecting(); const freshHistory = h.hold('history'); await h.reconnected();
    oldHistory.resolve(); await settle(); await h.layout(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    freshHistory.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
});

test('Repeated Retry while Join is held shares one Join operation', async () => {
    const gate = deferred(), h = harness({ joinGate: gate }); await settle(); h.input();
    await h.retry(); await h.retry();
    assert.equal(h.calls.filter(c => c.method === 'JoinConversation').length, 1);
    gate.resolve(); await settle(); await h.layout();
    assert.equal(h.element('chat-send').disabled, false);
});

test('Removal during Join or history recovery never re-enables Send', async () => {
    for (const phase of ['join', 'history']) {
        const gate = deferred(), h = harness(phase === 'join' ? { joinGate: gate } : { historyGate: gate });
        await settle(); h.input();
        h.emit('ConversationRemoved', { conversationId: 42, totalUnreadCount: 0 });
        gate.resolve(); await settle(); await h.layout(); await h.enter(); await h.submit();
        assert.equal(h.element('chat-send').disabled, true);
        assert.equal(h.element('chat-input').value, 'Draft stays'); assert.equal(sends(h).length, 0);
    }
});

test('Close disables Send and explicit Retry starts and rejoins the room', async () => {
    const h = harness(); await settle(); h.input(); await h.close(); await h.enter();
    assert.equal(h.element('chat-send').disabled, true); assert.equal(sends(h).length, 0);
    await h.retry(); await h.layout();
    assert.equal(h.calls.filter(c => c.method === 'JoinConversation').length, 2);
    assert.equal(h.element('chat-send').disabled, false);
});

test('Shift Enter and composing Enter keep the ready draft without sending', async () => {
    const h = harness(); await settle(); h.input();
    assert.equal(await h.enter({ shiftKey: true }), false);
    assert.equal(await h.enter({ isComposing: true }), false);
    assert.equal(sends(h).length, 0); assert.equal(h.element('chat-input').value, 'Draft stays');
    await h.enter(); assert.equal(sends(h).length, 1);
});
