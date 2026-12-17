'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const sourcePath = process.env.MINET_NOTIFICATION_SOURCE || path.join(__dirname, '../../MiNet/wwwroot/js/notifications.js');
const input = fs.readFileSync(sourcePath, 'utf8');
// An explicit in-tree Razor snapshot lets the same tests exercise the original inline script.
const source = sourcePath.endsWith('.cshtml') ? input.match(/<script>\s*([\s\S]*?)<\/script>/)[1] : input;
const deferred = () => {
    let resolve, reject;
    const promise = new Promise((yes, no) => { resolve = yes; reject = no; });
    return {promise, resolve, reject};
};
const settle = async () => { for (let i = 0; i < 4; i++) await new Promise(resolve => setImmediate(resolve)); };
const escapeText = value => value.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const decodeText = value => value.replace(/&(#x[\da-f]+|#\d+|amp|lt|gt|quot|apos|nbsp);/gi, (_, entity) => {
    if (entity[0] === '#') return String.fromCodePoint(entity[1].toLowerCase() === 'x' ? parseInt(entity.slice(2), 16) : Number(entity.slice(1)));
    return {amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: '\u00a0'}[entity.toLowerCase()];
});
// This fixture models the text/HTML properties used here, not layout or a complete HTML parser.
function element(id, handlers, initialText = '') {
    let html = escapeText(initialText), text = initialText;
    return {
        hidden: true,
        get innerHTML() { return html; },
        set innerHTML(value) { html = String(value); text = decodeText(html.replace(/<!--[\s\S]*?-->|<[^>]*>/g, '')); },
        get textContent() { return text; },
        set textContent(value) { text = value == null ? '' : String(value); html = escapeText(text); },
        addEventListener(name, fn) { handlers.set(id + ':' + name, fn); }
    };
}
function harness() {
    const handlers = new Map(), requests = [], events = new Map(), navigations = [];
    const elements = new Map(['notificationsCount', 'notificationsBtn', 'notification-dropdown', 'notification-error']
        .map(id => [id, element(id, handlers, id === 'notificationsCount' ? '0' : '')]));
    let reconnected;
    const started = deferred();
    const hub = {on(name, fn) { events.set(name, fn); }, onreconnected(fn) { reconnected = fn; }, start() { return started.promise; }};
    const document = {
        readyState: 'loading', getElementById(id) { return elements.get(id); },
        querySelector() { return {value: 'fixture-csrf'}; },
        addEventListener(name, fn) { handlers.set(name, fn); }
    };
    const fetch = (url, options) => {
        const gate = deferred(); requests.push({url, options, gate}); return gate.promise;
    };
    const builder = function() { this.withUrl = this.withAutomaticReconnect = () => this; this.build = () => hub; };
    const context = vm.createContext({
        document, fetch, signalR: {HubConnectionBuilder: builder},
        location: {assign(href) { navigations.push(href); }},
        addEventListener(name, fn) { handlers.set('window:' + name, fn); },
        console: {log() {}, warn() {}, error() {}}, setTimeout, clearTimeout
    });
    // Browser classic scripts bind top-level functions to window, which is the global object.
    vm.runInContext('globalThis.window = globalThis; globalThis.self = globalThis;', context);
    vm.runInContext(source, context, {filename: sourcePath});
    handlers.get('DOMContentLoaded')();
    const respond = (request, value, response = {}) => {
        assert.ok(request, 'The expected request must exist before responding.');
        request.gate.resolve({ok: true, status: 200, redirected: false, json: async () => value, text: async () => value, ...response});
    };
    return {
        context, elements, requests, respond, started, navigations,
        receive: value => events.get('ReceiveNotification')(value), reconnect: () => reconnected?.(),
        read: id => context.window.setNotificationAsRead(id),
        open: () => handlers.get('notificationsBtn:click')(), online: () => handlers.get('window:online')?.(),
        clickLink(id, overrides = {}) {
            const event = {
                button: 0, preventDefault() { this.defaultPrevented = true; },
                target: {closest: () => ({dataset: {notificationId: String(id)}, href: '/Home/Details?postId=4'})},
                ...overrides
            };
            return {event, completion: handlers.get('notification-dropdown:click')(event)};
        }
    };
}
const counts = h => h.requests.filter(request => request.url.includes('/GetCount'));
const lists = h => h.requests.filter(request => request.url.includes('/GetNotifications'));
const reads = h => h.requests.filter(request => request.options?.method === 'POST');
const feedback = h => h.elements.get('notification-error');

// Keep the original four regressions runnable against both the asset and the staged legacy snapshot.
test('initial count GET cannot roll back a newer realtime count', async () => {
    const h = harness(); h.receive(7); h.respond(h.requests[0], 2); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '7');
});

test('notification reconnect refreshes authoritative count', async () => {
    const h = harness(); h.respond(h.requests[0], 1); await settle(); h.reconnect(); await settle();
    assert.equal(h.requests.length, 2);
    h.respond(h.requests[1], 9); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '9');
});

test('mark read count refresh cannot replace a later live event', async () => {
    const h = harness(); h.respond(h.requests[0], 4); await settle();
    const reading = h.read(10); await settle();
    assert.equal(h.requests[1].options.method, 'POST');
    assert.equal(h.requests[1].options.headers.RequestVerificationToken, 'fixture-csrf');
    h.respond(h.requests[1], '<p>Read</p>'); await settle();
    const count = counts(h)[1]; assert.ok(count);
    h.receive(8); h.respond(count, 3); await reading; await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '8');
});

test('repeated clicks share one pending read request', async () => {
    const h = harness(); h.respond(h.requests[0], 3); await settle();
    const first = h.read(10), second = h.read(10); await settle();
    assert.equal(reads(h).length, 1);
    h.respond(reads(h)[0], 'Read'); await settle();
    h.respond(counts(h)[1], 2); await Promise.all([first, second]);
});

test('VM shares window and classic-script globals and reflects DOM text writes', () => {
    const h = harness();
    assert.equal(vm.runInContext('window === globalThis && self === window', h.context), true);
    vm.runInContext('function notificationGlobalProbe() { return 17; }', h.context);
    assert.equal(h.context.window.notificationGlobalProbe(), 17);
    const badge = h.elements.get('notificationsCount');
    badge.innerHTML = 7;
    assert.equal(badge.textContent, '7');
    badge.innerHTML = '<span>Read &amp; safe &#33;</span>';
    assert.equal(badge.textContent, 'Read & safe !');
    badge.textContent = '<b>&';
    assert.equal(badge.innerHTML, '&lt;b&gt;&amp;');
});

test('successful subscription repairs the initial count subscription gap', async () => {
    const h = harness(); h.respond(counts(h)[0], 1); await settle();
    h.started.resolve(); await settle();
    assert.equal(counts(h).length, 2);
    h.respond(counts(h)[1], 6); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '6');
});

test('newer count request wins when older count completes last', async () => {
    const h = harness(); h.online(); await settle();
    h.respond(counts(h)[1], 5); await settle();
    h.respond(counts(h)[0], 1); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '5');
});

test('newer dropdown GET wins when responses complete in reverse order', async () => {
    const h = harness(); h.open(); h.open();
    h.respond(lists(h)[1], '<p>New list</p>'); await settle();
    h.respond(lists(h)[0], '<p>Old list</p>'); await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'New list');
});

test('dropdown GET started during a read cannot restore unread markup', async () => {
    const h = harness(); const reading = h.read(10); await settle(); h.open();
    h.respond(reads(h)[0], '<p>Read list</p>'); await settle();
    h.respond(counts(h).at(-1), 0); await reading;
    h.respond(lists(h)[0], '<p>Stale unread list</p>'); await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Read list');
});

test('overlapping reads keep the final server state and do not wait for old count GETs', async () => {
    const h = harness(); const first = h.read(10), second = h.read(11); await settle();
    if (reads(h).length === 2) {
        // If both POSTs run together, the second may commit before the first.
        h.respond(reads(h)[1], '<p>10 unread, 11 read</p>'); await settle();
        h.respond(reads(h)[0], '<p>10 and 11 read</p>');
    } else {
        h.respond(reads(h)[0], '<p>10 read, 11 unread</p>'); await settle();
        assert.equal(reads(h).length, 2, 'The second POST must proceed while the first count GET is held.');
        h.respond(reads(h)[1], '<p>10 and 11 read</p>');
    }
    await settle();
    for (const request of counts(h).slice(1)) h.respond(request, 0);
    await Promise.all([first, second]);
    assert.equal(h.elements.get('notification-dropdown').textContent, '10 and 11 read');
    assert.equal(h.elements.get('notificationsCount').textContent, '0');
});

test('numeric and string forms of one notification share a pending read', async () => {
    const h = harness(); const first = h.read(10), second = h.read('10'); await settle();
    assert.equal(reads(h).length, 1);
    h.respond(reads(h)[0], '<p>Read</p>'); await settle(); h.respond(counts(h).at(-1), 0);
    assert.deepEqual(await Promise.all([first, second]), [true, true]);
});

test('realtime during a read reconciles list after the mutation snapshot', async () => {
    const h = harness(); const reading = h.read(10); await settle(); h.receive(3);
    h.respond(reads(h)[0], '<p>Old mutation snapshot</p>'); await settle();
    assert.equal(lists(h).length, 1);
    h.respond(lists(h)[0], '<p>Read plus new notification</p>'); h.respond(counts(h).at(-1), 3);
    await reading; await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Read plus new notification');
});

test('late count failure cannot replace newer realtime success with an error', async () => {
    const h = harness(); h.receive(9); h.requests[0].gate.reject(new Error('offline')); await settle();
    assert.equal(feedback(h).hidden, true);
    assert.equal(h.elements.get('notificationsCount').textContent, '9');
});

test('late list failure cannot replace a newer successful dropdown load', async () => {
    const h = harness(); h.open(); h.open();
    h.respond(lists(h)[1], '<p>Current list</p>'); await settle();
    lists(h)[0].gate.reject(new Error('offline')); await settle();
    assert.equal(feedback(h).hidden, true);
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Current list');
});

test('successful count retry clears its previous failure', async () => {
    const h = harness(); h.respond(counts(h)[0], null, {ok: false, status: 503}); await settle();
    assert.equal(feedback(h).hidden, false);
    h.online(); h.respond(counts(h)[1], 4); await settle();
    assert.equal(feedback(h).hidden, true);
    assert.equal(h.elements.get('notificationsCount').textContent, '4');
});

test('count success does not erase an outstanding list failure', async () => {
    const h = harness(); h.open(); h.respond(lists(h)[0], '', {ok: false, status: 500}); await settle();
    h.respond(counts(h)[0], 1); await settle();
    assert.equal(feedback(h).hidden, false);
    assert.match(feedback(h).textContent, /could not be loaded/);
    h.open(); h.respond(lists(h)[1], '<p>Recovered</p>'); await settle();
    assert.equal(feedback(h).hidden, true);
});

test('failed read remains retryable and is not erased by a successful list load', async () => {
    const h = harness(); const first = h.read(10); await settle();
    h.respond(reads(h)[0], '', {ok: false, status: 403}); assert.equal(await first, false);
    h.open(); h.respond(lists(h)[0], '<p>Still unread</p>'); await settle();
    assert.equal(feedback(h).hidden, false);
    assert.match(feedback(h).textContent, /could not be marked as read/);
    const retry = h.read(10); await settle(); assert.equal(reads(h).length, 2);
    h.respond(reads(h)[1], '<p>Read</p>'); await settle(); h.respond(counts(h).at(-1), 0);
    assert.equal(await retry, true); assert.equal(feedback(h).hidden, true);
});

test('read redirect to login is a failure and never navigates to the notification', async () => {
    const h = harness(); const {event, completion} = h.clickLink(10); await settle();
    h.respond(reads(h)[0], '<form>Login</form>', {redirected: true}); await settle();
    for (const request of counts(h).slice(1)) h.respond(request, 0);
    await completion;
    assert.equal(event.defaultPrevented, true);
    assert.deepEqual(h.navigations, []);
    assert.notEqual(h.elements.get('notification-dropdown').innerHTML, '<form>Login</form>');
    assert.match(feedback(h).textContent, /could not be marked as read/);
});

test('ordinary notification click navigates only after a successful read', async () => {
    const h = harness(); const {event, completion} = h.clickLink(10); await settle();
    assert.equal(event.defaultPrevented, true); assert.deepEqual(h.navigations, []);
    h.respond(reads(h)[0], '<p>Read</p>'); await settle(); h.respond(counts(h).at(-1), 0);
    await completion; assert.deepEqual(h.navigations, ['/Home/Details?postId=4']);
});

test('delegated click navigates after POST success while the count GET is held', async () => {
    const h = harness(); h.respond(counts(h)[0], 1); await settle();
    const {event, completion} = h.clickLink(10); await settle();
    assert.equal(event.defaultPrevented, true); assert.deepEqual(h.navigations, []);
    h.respond(reads(h)[0], '<p>Read</p>'); await settle();
    assert.equal(counts(h).length, 2, 'The background count refresh must still start.');
    assert.deepEqual(h.navigations, ['/Home/Details?postId=4'], 'A held count GET must not delay navigation after POST success.');
    await completion;
    h.respond(counts(h)[1], 0); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '0');
});

test('delegated click navigates after POST success while the reconciliation list GET is held', async () => {
    const h = harness(); h.respond(counts(h)[0], 1); await settle();
    const {event, completion} = h.clickLink(10); await settle();
    h.receive(3); h.respond(reads(h)[0], '<p>Old mutation snapshot</p>'); await settle();
    assert.equal(event.defaultPrevented, true); assert.equal(lists(h).length, 1);
    h.respond(counts(h)[1], 3); await settle();
    assert.deepEqual(h.navigations, ['/Home/Details?postId=4'], 'A held list GET must not delay navigation after POST success.');
    assert.notEqual(h.elements.get('notification-dropdown').textContent, 'Old mutation snapshot');
    await completion;
    h.respond(lists(h)[0], '<p>Read plus new notification</p>'); await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Read plus new notification');
});

test('background refresh failures after click navigation stay handled and can retry', async () => {
    const h = harness(); h.respond(counts(h)[0], 1); await settle();
    const {completion} = h.clickLink(10); await settle(); h.receive(3);
    h.respond(reads(h)[0], '<p>Old mutation snapshot</p>'); await settle();
    assert.deepEqual(h.navigations, ['/Home/Details?postId=4']); await completion;
    counts(h)[1].gate.reject(new Error('count offline')); await settle();
    assert.match(feedback(h).textContent, /could not be refreshed/);
    lists(h)[0].gate.reject(new Error('list offline')); await settle();
    assert.match(feedback(h).textContent, /could not be loaded/);
    h.online(); await settle();
    h.respond(counts(h)[2], 2); h.respond(lists(h)[1], '<p>Recovered read list</p>'); await settle();
    assert.equal(feedback(h).hidden, true);
    assert.equal(h.elements.get('notificationsCount').textContent, '2');
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Recovered read list');
    assert.deepEqual(h.navigations, ['/Home/Details?postId=4']);
});

for (const failure of ['HTTP', 'network', 'body']) {
    test(`delegated click ${failure} POST failure never navigates and remains retryable`, async () => {
        const h = harness(); const {event, completion} = h.clickLink(10); await settle();
        if (failure === 'HTTP') h.respond(reads(h)[0], '', {ok: false, status: 500});
        else if (failure === 'network') reads(h)[0].gate.reject(new Error('offline'));
        else h.respond(reads(h)[0], '', {text: async () => { throw new Error('body interrupted'); }});
        await completion;
        assert.equal(event.defaultPrevented, true); assert.deepEqual(h.navigations, []);
        assert.match(feedback(h).textContent, /could not be marked as read/);
        const retry = h.clickLink(10); await settle(); assert.equal(reads(h).length, 2);
        h.respond(reads(h)[1], '<p>Read</p>'); await settle(); h.respond(counts(h).at(-1), 0);
        await retry.completion; await settle();
        assert.deepEqual(h.navigations, ['/Home/Details?postId=4']);
        assert.equal(feedback(h).hidden, true);
    });
}

test('modified clicks keep the browser default and do not mark read', async () => {
    const h = harness();
    for (const overrides of [{ctrlKey: true}, {metaKey: true}, {shiftKey: true}, {altKey: true}, {button: 1}]) {
        const {event, completion} = h.clickLink(10, overrides); await completion;
        assert.equal(event.defaultPrevented, undefined);
    }
    assert.equal(reads(h).length, 0);
});

test('live notification refreshes an already requested list and fences the old GET', async () => {
    const h = harness(); h.open(); h.receive(7); await settle();
    assert.equal(lists(h).length, 2);
    h.respond(lists(h)[1], '<p>Includes live notification</p>'); await settle();
    h.respond(lists(h)[0], '<p>Before live notification</p>'); await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Includes live notification');
});

test('reconnect refreshes count and an already requested list together', async () => {
    const h = harness(); h.open(); h.reconnect(); await settle();
    assert.equal(counts(h).length, 2); assert.equal(lists(h).length, 2);
    h.respond(counts(h)[1], 8); h.respond(lists(h)[1], '<p>Includes offline notifications</p>'); await settle();
    h.respond(counts(h)[0], 1); h.respond(lists(h)[0], '<p>Old list</p>'); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '8');
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Includes offline notifications');
});

test('failed mutation releases the queue so another notification remains readable', async () => {
    const h = harness(); const first = h.read(10), second = h.read(11); await settle();
    reads(h)[0].gate.reject(new Error('offline')); await settle();
    assert.equal(await first, false); assert.equal(reads(h).length, 2);
    h.respond(reads(h)[1], '<p>11 read</p>'); await settle(); h.respond(counts(h).at(-1), 1);
    assert.equal(await second, true);
    assert.equal(h.elements.get('notification-dropdown').textContent, '11 read');
});

test('list redirect to login preserves the current dropdown with an error', async () => {
    const h = harness(); h.open(); h.respond(lists(h)[0], '<p>Current list</p>'); await settle();
    h.open(); h.respond(lists(h)[1], '<form>Login</form>', {redirected: true}); await settle();
    assert.equal(h.elements.get('notification-dropdown').textContent, 'Current list');
    assert.match(feedback(h).textContent, /could not be loaded/);
});

test('invalid realtime payloads do not discard a valid pending count GET', async () => {
    const h = harness();
    for (const value of [null, '', '7', -1, 1.5, Number.MAX_SAFE_INTEGER + 1]) h.receive(value);
    h.respond(counts(h)[0], 3); await settle();
    assert.equal(h.elements.get('notificationsCount').textContent, '3');
});

test('failed hub start shows actionable feedback and reconnect clears it', async () => {
    const h = harness(); h.started.reject(new Error('offline')); await settle();
    assert.match(feedback(h).textContent, /disconnected/);
    h.reconnect(); h.respond(counts(h).at(-1), 3); await settle();
    assert.equal(feedback(h).hidden, true);
});
