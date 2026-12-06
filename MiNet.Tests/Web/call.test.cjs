'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../MiNet/wwwroot/js/call.js'), 'utf8');

function deferred() {
    let resolve, reject;
    const promise = new Promise((yes, no) => { resolve = yes; reject = no; });
    return { promise, resolve, reject };
}
async function settle() { for (let n = 0; n < 6; n++) await new Promise(resolve => setImmediate(resolve)); }
function call(id = 10, status = 0, initiatedByUserId = 1, kind = 0) {
    return { id, status, initiatedByUserId, kind, conversationId: 3, participants: [{ userId: 1, name: 'One' }, { userId: 2, name: 'Two' }] };
}
function stream(video = false) {
    const tracks = [{ id: 'mic', kind: 'audio', enabled: true, stopped: 0, stop() { this.stopped++; } }];
    if (video) tracks.push({ id: 'cam', kind: 'video', enabled: true, stopped: 0, stop() { this.stopped++; } });
    return {
        getTracks: () => tracks,
        getAudioTracks: () => tracks.filter(t => t.kind === 'audio'),
        getVideoTracks: () => tracks.filter(t => t.kind === 'video')
    };
}
function harness(options = {}) {
    const elements = new Map();
    const documentEvents = new Map();
    const windowEvents = new Map();
    const hooks = new Map();
    const invocations = [];
    const mediaRequests = [];
    const peers = [];
    const fetches = [];
    let starts = 0, stops = 0;
    function element(id) {
        if (!elements.has(id)) elements.set(id, {
            id, dataset: {}, hidden: true, disabled: false, open: false, srcObject: null, textContent: '', handlers: new Map(),
            addEventListener(type, callback) { this.handlers.set(type, callback); },
            showModal() { this.open = true; }, close() { this.open = false; }, play() { return Promise.resolve(); }
        });
        return elements.get(id);
    }
    element('minet-call-root').dataset.currentUserId = '1';
    const hub = {
        state: 'Disconnected',
        on(type, callback) { hooks.set(type, callback); },
        onreconnecting(callback) { hooks.set('reconnecting', callback); },
        onreconnected(callback) { hooks.set('reconnected', callback); },
        onclose(callback) { hooks.set('close', callback); },
        async start() { starts++; if (options.start) await options.start(); this.state = 'Connected'; },
        async stop() { stops++; this.state = 'Disconnected'; },
        async invoke(method, ...args) {
            invocations.push({ method, args });
            if (options.invoke) {
                const result = options.invoke(method, args);
                if (result !== undefined) return await result;
            }
            if (method === 'StartCall') return call();
            if (method === 'AcceptCall' || method === 'ResumeCall') return call(args[0], 1, 2);
            return call(args[0], 6);
        }
    };
    class Builder {
        withUrl(url) { assert.equal(url, '/callHub'); return this; }
        withAutomaticReconnect() { return this; }
        build() { return hub; }
    }
    class Peer {
        constructor(config) { this.config = config; this.connectionState = 'new'; this.closed = false; this.operations = []; peers.push(this); }
        addTrack(track) { this.operations.push(['track', track.id]); }
        async createOffer() { return options.offer ? await options.offer() : { type: 'offer', sdp: 'offer' }; }
        async createAnswer() { this.operations.push(['answer']); return { type: 'answer', sdp: 'answer' }; }
        async setLocalDescription(value) { this.localDescription = { ...value, toJSON() { return value; } }; this.operations.push(['local', value.type]); }
        async setRemoteDescription(value) { this.remoteDescription = value; this.operations.push(['remote', value.type]); if (options.remote) await options.remote(value); }
        async addIceCandidate(value) { this.operations.push(['ice', value.candidate]); }
        close() { this.closed = true; }
    }
    const window = {
        signalR: { HubConnectionBuilder: Builder, HubConnectionState: { Connected: 'Connected', Disconnected: 'Disconnected', Connecting: 'Connecting', Reconnecting: 'Reconnecting' } },
        RTCPeerConnection: Peer, location: { href: 'https://minet.test/Chat' },
        addEventListener(type, callback) { windowEvents.set(type, callback); }
    };
    const context = {
        window, document: { getElementById: element, addEventListener(type, callback) { documentEvents.set(type, callback); } },
        navigator: { mediaDevices: { getUserMedia(constraints) { mediaRequests.push(constraints); return options.media ? options.media(constraints) : Promise.resolve(stream(constraints.video)); } } },
        MediaStream: class { constructor() { this.tracks = []; } getTracks() { return this.tracks; } addTrack(track) { this.tracks.push(track); } },
        RTCSessionDescription: class { constructor(value) { Object.assign(this, value); } },
        RTCIceCandidate: class { constructor(value) { Object.assign(this, value); } },
        AbortController, URL,
        setInterval: options.setInterval || setInterval,
        clearInterval: options.clearInterval || clearInterval,
        fetch: async (url, init) => {
            fetches.push({ url, init });
            return options.fetch ? await options.fetch(url, init) : { ok: true, json: async () => [] };
        }
    };
    vm.runInNewContext(source, context, { filename: 'call.js' });
    return {
        api: window.MiNetCall, hub, invocations, mediaRequests, peers, fetches, element,
        get starts() { return starts; }, get stops() { return stops; },
        emit: (name, value) => hooks.get(name)?.(value),
        click: name => element(`minet-call-${name}`).handlers.get('click')?.(),
        pagehide: () => windowEvents.get('pagehide')?.(),
        escape: () => element('minet-call-dialog').handlers.get('cancel')?.({ preventDefault() {} }),
        logout: () => documentEvents.get('submit')?.({ target: { action: 'https://minet.test/Authentication/Logout' } })
    };
}

test('incoming state and signaling never request microphone or camera without user action', async () => {
    const h = harness();
    await h.emit('IncomingCall', call(10, 0, 2, 1));
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"x"}' });
    await h.emit('CallStateChanged', call(10, 1, 2, 1));
    await settle();
    assert.equal(h.mediaRequests.length, 0);
    assert.equal(h.peers.length, 0);
    assert.equal(h.element('minet-call-resume-media').hidden, false);
});

test('cancel while permission is pending stops late tracks without creating a server call', async () => {
    const permission = deferred(); const media = stream(true);
    const h = harness({ media: () => permission.promise });
    const pending = h.api.start(3, 'video');
    await h.click('end');
    permission.resolve(media); await pending;
    assert.ok(media.getTracks().every(track => track.stopped === 1));
    assert.equal(h.invocations.filter(i => i.method === 'StartCall').length, 0);
    assert.equal(h.element('minet-call-dialog').open, false);
});

test('cancel during StartCall cancels the returned identity and cannot reopen a stale call', async () => {
    const created = deferred(); const media = stream();
    const h = harness({ media: () => Promise.resolve(media), invoke: method => method === 'StartCall' ? created.promise : undefined });
    const pending = h.api.start(3, 'audio'); await settle();
    await h.click('end');
    created.resolve(call(71)); await pending;
    assert.ok(h.invocations.some(i => i.method === 'CancelCall' && i.args[0] === 71));
    await h.emit('CallStateChanged', call(71, 1));
    assert.equal(h.element('minet-call-dialog').open, false);
    assert.equal(media.getTracks()[0].stopped, 1);
});

test('a late StartCall result cannot clean up or replace the next call', async () => {
    const first = deferred(); let count = 0;
    const h = harness({ invoke: method => method === 'StartCall' ? (++count === 1 ? first.promise : Promise.resolve(call(72))) : undefined });
    const old = h.api.start(3, 'audio'); await settle(); await h.click('end');
    await h.api.start(3, 'video');
    first.resolve(call(71)); await old;
    assert.equal(h.element('minet-call-dialog').open, true);
    assert.ok(h.invocations.some(i => i.method === 'CancelCall' && i.args[0] === 71));
    assert.equal(h.element('minet-call-local-video').srcObject.getVideoTracks().length, 1);
});

test('page disposal stops a permission grant that resolves later and stops signaling', async () => {
    const permission = deferred(); const media = stream();
    const h = harness({ media: () => permission.promise });
    const pending = h.api.start(3, 'audio'); h.pagehide(); permission.resolve(media); await pending;
    assert.equal(media.getTracks()[0].stopped, 1);
    assert.equal(h.stops, 1);
    assert.equal(h.element('minet-call-dialog').open, false);
    await assert.rejects(h.api.start(3, 'audio'), /closed/);
});

test('terminal state during ICE fetch cannot allocate a peer or retain media', async () => {
    const ice = deferred(); const media = stream();
    const h = harness({ media: () => Promise.resolve(media), fetch: () => ice.promise });
    await h.api.start(3, 'audio');
    const accepted = h.emit('CallStateChanged', call(10, 1)); await settle();
    await h.emit('CallStateChanged', call(10, 6));
    ice.resolve({ ok: true, json: async () => [] }); await accepted;
    assert.equal(h.peers.length, 0);
    assert.equal(media.getTracks()[0].stopped, 1);
    assert.equal(h.element('minet-call-dialog').open, false);
    assert.equal(h.fetches[0].init.signal.aborted, true);
});

test('late AcceptCall acknowledgement cannot restore an ended call', async () => {
    const accepted = deferred(); const media = stream();
    const h = harness({ media: () => Promise.resolve(media), invoke: method => method === 'AcceptCall' ? accepted.promise : undefined });
    await h.emit('IncomingCall', call(19, 0, 2));
    const pending = h.click('accept'); await settle();
    await h.emit('CallStateChanged', call(19, 6, 2));
    accepted.resolve(call(19, 1, 2)); await pending;
    assert.equal(h.element('minet-call-dialog').open, false);
    assert.equal(media.getTracks()[0].stopped, 1);
    assert.equal(h.peers.length, 0);
});

test('initial hub start is shared with an outgoing call', async () => {
    const connected = deferred(); const h = harness({ start: () => connected.promise });
    const pending = h.api.start(3, 'audio'); await settle();
    assert.equal(h.starts, 1);
    connected.resolve(); await pending;
    assert.equal(h.starts, 1);
    assert.equal(h.invocations.filter(i => i.method === 'StartCall').length, 1);
});

test('permission denial releases the outgoing dialog and allows a later attempt', async () => {
    let attempt = 0;
    const h = harness({ media: () => ++attempt === 1 ? Promise.reject(new Error('Permission denied')) : Promise.resolve(stream()) });
    await assert.rejects(h.api.start(3, 'audio'), /Permission denied/);
    assert.equal(h.element('minet-call-dialog').open, false);
    await h.api.start(3, 'audio');
    assert.equal(h.element('minet-call-dialog').open, true);
});

test('callee drains early ICE after the offer, answers, and disposes local and remote media', async () => {
    const local = stream(true); const remote = stream(true);
    const h = harness({ media: () => Promise.resolve(local) });
    await h.emit('IncomingCall', call(10, 0, 2, 1));
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'ice', payload: '{"candidate":"early"}' });
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"x"}' });
    await h.click('accept'); await settle();
    const pc = h.peers[0];
    assert.ok(pc);
    assert.ok(pc.operations.findIndex(x => x[0] === 'remote') < pc.operations.findIndex(x => x[0] === 'ice'));
    assert.ok(h.invocations.some(i => i.method === 'RelayCallSignal' && i.args[1] === 'answer'));
    pc.ontrack({ streams: [remote] });
    await h.click('end');
    assert.equal(pc.closed, true);
    assert.ok(local.getTracks().every(track => track.stopped === 1));
    assert.ok(remote.getTracks().every(track => track.stopped === 1));
});

test('late createOffer never signals against a replacement call', async () => {
    const offer = deferred(); const h = harness({ offer: () => offer.promise });
    await h.api.start(3, 'audio');
    const pending = h.emit('CallStateChanged', call(10, 1)); await settle();
    await h.click('end'); await h.api.start(3, 'audio');
    offer.resolve({ type: 'offer', sdp: 'old' }); await pending;
    assert.equal(h.invocations.filter(i => i.method === 'RelayCallSignal').length, 0);
    assert.equal(h.peers[0].closed, true);
});

test('Escape ends a ringing call and logout synchronously releases media', async () => {
    const first = stream(); const second = stream(); let request = 0;
    const h = harness({ media: () => Promise.resolve(++request === 1 ? first : second) });
    await h.api.start(3, 'audio'); h.escape(); await settle();
    assert.equal(first.getTracks()[0].stopped, 1);
    await h.api.start(3, 'audio'); h.logout();
    assert.equal(second.getTracks()[0].stopped, 1);
    assert.equal(h.stops, 1);
    assert.equal(h.element('minet-call-dialog').open, false);
});

test('older ringing acknowledgement cannot regress an accepted call', async () => {
    const created = deferred();
    const h = harness({ invoke: method => method === 'StartCall' ? created.promise : undefined });
    const pending = h.api.start(3, 'audio'); await settle();
    await h.emit('CallStateChanged', call(10, 1));
    created.resolve(call(10, 0)); await pending;
    assert.equal(h.element('minet-call-end').textContent, 'End call');
    assert.ok(h.peers.length === 1);
});

test('final hub close stops media and remote state cannot reopen that call', async () => {
    const media = stream(); const h = harness({ media: () => Promise.resolve(media) });
    await h.api.start(3, 'audio'); h.emit('close'); await h.emit('CallStateChanged', call());
    assert.equal(media.getTracks()[0].stopped, 1);
    assert.equal(h.element('minet-call-dialog').open, false);
    assert.equal(h.element('minet-call-error').hidden, false);
});

test('server connected state alone cannot report local media connected', async () => {
    const h = harness();
    await h.emit('IncomingCall', call(10, 2, 2, 1));
    assert.equal(h.element('minet-call-status').textContent, 'Connecting media…');
    assert.equal(h.mediaRequests.length, 0);
    assert.equal(h.element('minet-call-resume-media').hidden, false);
});

test('signaling queue bounds include work waiting behind a pending description', async () => {
    const description = deferred();
    const h = harness({ remote: () => description.promise });
    await h.emit('IncomingCall', call(10, 0, 2));
    await h.click('accept');
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"x"}' });
    await settle();
    for (let n = 0; n < 300; n++) h.emit('CallSignal', {
        callId: 10, senderId: 2, signalType: 'ice', payload: JSON.stringify({ candidate: `candidate-${n}` })
    });
    description.resolve(); await settle();
    assert.equal(h.peers[0].operations.filter(op => op[0] === 'ice').length, 127);
    await h.click('end');
});

test('media heartbeat runs only for a connected peer and stops on disconnect and cleanup', async () => {
    const timers = new Map(); let next = 0;
    const h = harness({
        setInterval(callback, milliseconds) { assert.equal(milliseconds, 5000); timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
    const pc = h.peers[0];
    assert.equal(timers.size, 0);
    pc.connectionState = 'connected'; pc.onconnectionstatechange(); await settle();
    assert.equal(timers.size, 1);
    [...timers.values()][0](); await settle();
    assert.equal(h.invocations.filter(i => i.method === 'HeartbeatCall').length, 1);
    pc.connectionState = 'disconnected'; pc.onconnectionstatechange();
    assert.equal(timers.size, 0);
    pc.connectionState = 'connected'; pc.onconnectionstatechange(); await settle();
    assert.equal(timers.size, 1);
    await h.click('end');
    assert.equal(timers.size, 0);
});
