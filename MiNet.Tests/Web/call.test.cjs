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
    const hubHooks = [];
    const hubs = [];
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
    function createHub() {
        const hooks = new Map();
        const index = hubs.length;
        const hub = {
            state: 'Disconnected',
            on(type, callback) { hooks.set(type, callback); },
            onreconnecting(callback) { hooks.set('reconnecting', callback); },
            onreconnected(callback) { hooks.set('reconnected', callback); },
            onclose(callback) { hooks.set('close', callback); },
            async start() { starts++; if (options.start) await options.start(index); this.state = 'Connected'; },
            async stop() { stops++; if (options.stop) await options.stop(index); this.state = 'Disconnected'; },
            async invoke(method, ...args) {
                invocations.push({ method, args, hub: index });
                if (options.invoke) {
                    const result = options.invoke(method, args, index);
                    if (result !== undefined) return await result;
                }
                if (method === 'StartCall') return call();
                if (method === 'AcceptCall' || method === 'ResumeCall') return call(args[0], 1, 2);
                return call(args[0], 6);
            }
        };
        hubs.push(hub); hubHooks.push(hooks);
        return hub;
    }
    class Builder {
        withUrl(url) { assert.equal(url, '/callHub'); return this; }
        withAutomaticReconnect() { return this; }
        build() { return createHub(); }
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
        addEventListener(type, callback, settings) {
            const listeners = windowEvents.get(type) || [];
            listeners.push({ callback, once: settings?.once }); windowEvents.set(type, listeners);
        }
    };
    function emitWindow(type, event) {
        for (const listener of [...(windowEvents.get(type) || [])]) {
            if (listener.once) windowEvents.set(type, windowEvents.get(type).filter(value => value !== listener));
            listener.callback(event);
        }
    }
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
        api: window.MiNetCall, hubs, invocations, mediaRequests, peers, fetches, element,
        get hub() { return hubs.at(-1); },
        get starts() { return starts; }, get stops() { return stops; },
        emit: (name, value) => hubHooks.at(-1).get(name)?.(value),
        emitFrom: (index, name, value) => hubHooks[index].get(name)?.(value),
        click: name => element(`minet-call-${name}`).handlers.get('click')?.(),
        pagehide: (persisted = false) => emitWindow('pagehide', { persisted }),
        pageshow: (persisted = true) => emitWindow('pageshow', { persisted }),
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

test('BFCache pageshow rearms signaling and repeated pagehide releases each call', async () => {
    const timers = new Map(); let next = 0, callId = 9;
    const h = harness({
        invoke: method => method === 'StartCall' ? call(++callId, 0, 1, 1) : undefined,
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await settle(); h.pageshow(false); await settle();
    assert.equal(h.starts, 1);
    for (let n = 0; n < 2; n++) {
        await h.api.start(3, 'video'); await h.emit('CallStateChanged', call(10 + n, 1, 1, 1));
        const pc = h.peers.at(-1);
        pc.connectionState = 'connected'; pc.onconnectionstatechange(); await settle();
        const local = h.element('minet-call-local-video').srcObject;
        assert.equal(timers.size, 1);
        h.pagehide(true);
        assert.equal(pc.closed, true);
        assert.ok(local.getTracks().every(track => track.stopped === 1));
        assert.equal(timers.size, 0);
        assert.equal(h.element('minet-call-dialog').open, false);
        assert.equal(h.stops, n + 1);
        const requests = h.mediaRequests.length;
        h.pageshow(); await settle();
        assert.equal(h.starts, n + 2);
        assert.equal(h.mediaRequests.length, requests);
        assert.equal(h.element('minet-call-dialog').open, false);
    }
    await h.emit('IncomingCall', call(30, 0, 2));
    assert.equal(h.element('minet-call-accept').hidden, false);
    assert.equal(h.mediaRequests.length, 2);
    h.api.dispose();
});

for (const mode of ['dispose', 'logout', 'unload']) {
    test(`${mode} remains permanent across persisted pageshow`, async () => {
        const h = harness(); await settle();
        h.pagehide(true);
        if (mode === 'dispose') h.api.dispose();
        else if (mode === 'logout') h.logout();
        else h.pagehide(false);
        h.pageshow(); await settle();
        assert.equal(h.starts, 1);
        await assert.rejects(h.api.start(3, 'audio'), /closed/);
    });
}

test('old hub events and delayed stop cannot affect a restored BFCache call', async () => {
    const stopped = deferred();
    const h = harness({ stop: index => index === 0 ? stopped.promise : undefined });
    await settle(); h.pagehide(true); h.pageshow(); await settle();
    await h.api.start(3, 'video'); await h.emit('CallStateChanged', call(10, 1, 1, 1));
    const pc = h.peers[0]; const local = h.element('minet-call-local-video').srcObject;
    const text = h.element('minet-call-status').textContent;
    h.emitFrom(0, 'reconnecting');
    await h.emitFrom(0, 'reconnected');
    await h.emitFrom(0, 'CallStateChanged', call(10, 6));
    h.emitFrom(0, 'CallSignal', { callId: 10, senderId: 2, signalType: 'answer', payload: '{"type":"answer","sdp":"old"}' });
    h.emitFrom(0, 'close'); stopped.resolve(); await settle();
    assert.equal(h.hub.state, 'Connected');
    assert.equal(h.element('minet-call-dialog').open, true);
    assert.equal(h.element('minet-call-status').textContent, text);
    assert.equal(h.element('minet-call-error').hidden, true);
    assert.equal(pc.closed, false);
    assert.equal(pc.operations.filter(operation => operation[0] === 'remote').length, 0);
    assert.equal(h.invocations.filter(invocation => invocation.method === 'ResumeCall').length, 0);
    assert.ok(local.getTracks().every(track => track.stopped === 0));
    await h.click('end');
});

for (const failed of [false, true]) {
    test(`old hub start ${failed ? 'failure' : 'success'} cannot change the restored BFCache connection`, async () => {
        const started = deferred();
        const h = harness({ start: index => index === 0 ? started.promise : undefined });
        h.pagehide(true); h.pageshow(); await settle();
        if (failed) started.reject(new Error('Old start failure'));
        else started.resolve();
        await settle();
        assert.equal(h.starts, 2);
        assert.equal(h.hubs[0].state, 'Disconnected');
        assert.equal(h.element('minet-call-error').hidden, true);
        await h.api.start(3, 'audio');
        assert.equal(h.invocations.filter(invocation => invocation.method === 'StartCall').at(-1).hub, 1);
        h.api.dispose();
    });
}

test('late permission grant after BFCache restoration only releases its own tracks', async () => {
    const permission = deferred(); const oldMedia = stream(); const newMedia = stream(true); let requests = 0;
    const h = harness({ media: () => ++requests === 1 ? permission.promise : Promise.resolve(newMedia) });
    const old = h.api.start(3, 'audio');
    h.pagehide(true); h.pageshow(); await settle();
    await h.api.start(3, 'video'); permission.resolve(oldMedia); await old;
    assert.equal(oldMedia.getTracks()[0].stopped, 1);
    assert.ok(newMedia.getTracks().every(track => track.stopped === 0));
    assert.equal(h.element('minet-call-local-video').srcObject, newMedia);
    h.api.dispose();
});

test('late StartCall after BFCache restoration cannot send cleanup on the new hub', async () => {
    const created = deferred();
    const h = harness({ invoke: (method, args, index) => method === 'StartCall' ? (index === 0 ? created.promise : call(72)) : undefined });
    const old = h.api.start(3, 'audio'); await settle();
    h.pagehide(true); h.pageshow(); await settle();
    await h.api.start(3, 'video');
    created.resolve(call(71)); await old;
    assert.equal(h.element('minet-call-dialog').open, true);
    assert.equal(h.invocations.filter(invocation => invocation.hub === 1 && ['CancelCall', 'EndCall'].includes(invocation.method)).length, 0);
    h.api.dispose();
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

for (const failed of [false, true]) {
    test(`obsolete mark ${failed ? 'failure' : 'success'} cannot affect a replacement peer`, async () => {
        const offerRelay = deferred(); const oldMark = deferred(); const timers = new Map();
        let offers = 0, marks = 0, next = 0;
        const h = harness({
            invoke: (method, args) => {
                if (method === 'RelayCallSignal' && args[1] === 'offer' && ++offers === 1) return offerRelay.promise;
                if (method === 'MarkCallConnected' && ++marks === 1) return oldMark.promise;
            },
            setInterval(callback) { timers.set(++next, callback); return next; },
            clearInterval(id) { timers.delete(id); }
        });
        await h.api.start(3, 'audio');
        const preparing = h.emit('CallStateChanged', call(10, 1)); await settle();
        const oldPeer = h.peers[0];
        oldPeer.connectionState = 'connected'; oldPeer.onconnectionstatechange(); await settle();
        offerRelay.reject(new Error('Initial offer acknowledgement failed')); await preparing;
        assert.equal(oldPeer.closed, true);
        await h.click('resume-media'); await settle();
        const peer = h.peers[1];
        peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
        const activeTimer = [...timers.keys()];
        assert.equal(activeTimer.length, 1);
        if (failed) oldMark.reject(new Error('Obsolete mark failure'));
        else oldMark.resolve();
        await settle();
        assert.deepEqual([...timers.keys()], activeTimer);
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(peer.closed, false);
        h.api.dispose();
    });
}

for (const failed of [false, true]) {
    test(`obsolete mark ${failed ? 'failure' : 'success'} cannot confirm a newer media connection`, async () => {
        const oldMark = deferred(); const newMark = deferred(); const timers = new Map();
        let marks = 0, next = 0;
        const h = harness({
            invoke: method => method === 'MarkCallConnected' ? (++marks === 1 ? oldMark.promise : newMark.promise) : undefined,
            setInterval(callback) { timers.set(++next, callback); return next; },
            clearInterval(id) { timers.delete(id); }
        });
        await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
        const peer = h.peers[0];
        peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
        peer.connectionState = 'disconnected'; peer.onconnectionstatechange();
        peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
        if (failed) oldMark.reject(new Error('Obsolete mark failure'));
        else oldMark.resolve();
        await settle();
        assert.equal(marks, 2);
        assert.equal(timers.size, 0);
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        newMark.resolve(); await settle();
        assert.equal(timers.size, 1);
        h.api.dispose();
    });
}

for (const failed of [false, true]) {
    test(`obsolete ResumeCall ${failed ? 'failure' : 'success'} cannot affect a newer recovery`, async () => {
        const oldResume = deferred(); const newResume = deferred(); const timers = new Map();
        let resumes = 0, next = 0;
        const h = harness({
            invoke: method => method === 'ResumeCall' ? (++resumes === 1 ? oldResume.promise : newResume.promise) : undefined,
            setInterval(callback) { timers.set(++next, callback); return next; },
            clearInterval(id) { timers.delete(id); }
        });
        await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
        const peer = h.peers[0];
        peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
        h.hub.state = 'Reconnecting'; h.emit('reconnecting');
        h.hub.state = 'Connected'; const oldRecovery = h.emit('reconnected'); await settle();
        h.hub.state = 'Reconnecting'; h.emit('reconnecting');
        h.hub.state = 'Connected'; const newRecovery = h.emit('reconnected'); await settle();
        newResume.resolve(call(10, 1)); await newRecovery; await settle();
        const activeTimer = [...timers.keys()];
        if (failed) oldResume.reject(new Error('Obsolete resume failure'));
        else oldResume.resolve({ ...call(10, 1), participants: [{ userId: 1, name: 'One' }, { userId: 2, name: 'Stale peer name' }] });
        await oldRecovery; await settle();
        assert.equal(h.element('minet-call-dialog').open, true);
        assert.equal(h.element('minet-call-title').textContent, 'Audio call with Two');
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(peer.closed, false);
        assert.deepEqual([...timers.keys()], activeTimer);
        h.api.dispose();
    });
}

test('held ResumeCall blocks media reconnection confirmation and heartbeat until its ACK', async () => {
    const resume = deferred(); const timers = new Map(); let next = 0;
    const h = harness({
        invoke: method => method === 'ResumeCall' ? resume.promise : undefined,
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
    const peer = h.peers[0];
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    const marksBefore = h.invocations.filter(value => value.method === 'MarkCallConnected').length;
    h.hub.state = 'Reconnecting'; h.emit('reconnecting');
    h.hub.state = 'Connected'; const recovery = h.emit('reconnected'); await settle();
    peer.connectionState = 'disconnected'; peer.onconnectionstatechange();
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    assert.equal(timers.size, 0);
    assert.equal(h.invocations.filter(value => value.method === 'MarkCallConnected').length, marksBefore);
    resume.resolve(call(10, 1)); await recovery; await settle();
    assert.equal(timers.size, 1);
    assert.equal(h.invocations.filter(value => value.method === 'MarkCallConnected').length, marksBefore + 1);
    h.api.dispose();
});

test('obsolete heartbeat failure cannot change recovered media or unlock the current heartbeat', async () => {
    const oldHeartbeat = deferred(); const newHeartbeat = deferred(); const timers = new Map();
    let heartbeats = 0, next = 0;
    const h = harness({
        invoke: method => method === 'HeartbeatCall' ? (++heartbeats === 1 ? oldHeartbeat.promise : newHeartbeat.promise) : undefined,
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
    const peer = h.peers[0];
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    [...timers.values()][0](); await settle();
    peer.connectionState = 'disconnected'; peer.onconnectionstatechange();
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    const tick = [...timers.values()][0];
    tick(); await settle();
    assert.equal(heartbeats, 2);
    oldHeartbeat.reject(new Error('Obsolete heartbeat failure')); await settle();
    assert.equal(h.element('minet-call-status').textContent, 'Connected');
    tick(); await settle();
    assert.equal(heartbeats, 2);
    newHeartbeat.resolve(); await settle();
    tick(); await settle();
    assert.equal(heartbeats, 3);
    h.api.dispose();
});

test('duplicate connected callbacks preserve the current confirmation and heartbeat timer', async () => {
    const mark = deferred(); const timers = new Map(); let next = 0;
    const h = harness({
        invoke: method => method === 'MarkCallConnected' ? mark.promise : undefined,
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
    const peer = h.peers[0];
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); peer.onconnectionstatechange();
    await settle();
    assert.equal(h.invocations.filter(value => value.method === 'MarkCallConnected').length, 1);
    assert.equal(timers.size, 0);
    mark.resolve(); await settle();
    const activeTimer = [...timers.keys()];
    peer.onconnectionstatechange(); await settle();
    assert.deepEqual([...timers.keys()], activeTimer);
    assert.equal(activeTimer.length, 1);
    assert.equal(h.invocations.filter(value => value.method === 'MarkCallConnected').length, 1);
    h.api.dispose();
});

for (const failed of [false, true]) {
    test(`obsolete mark ${failed ? 'failure' : 'success'} cannot bypass a held signaling recovery`, async () => {
        const mark = deferred(); const resume = deferred(); const timers = new Map(); let next = 0, marks = 0;
        const h = harness({
            invoke: method => {
                if (method === 'MarkCallConnected' && ++marks === 1) return mark.promise;
                if (method === 'ResumeCall') return resume.promise;
            },
            setInterval(callback) { timers.set(++next, callback); return next; },
            clearInterval(id) { timers.delete(id); }
        });
        await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
        const peer = h.peers[0];
        peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
        h.hub.state = 'Reconnecting'; h.emit('reconnecting');
        h.hub.state = 'Connected'; const recovery = h.emit('reconnected'); await settle();
        if (failed) mark.reject(new Error('Obsolete signaling mark failure'));
        else mark.resolve();
        await settle();
        assert.equal(timers.size, 0);
        assert.equal(h.element('minet-call-dialog').open, true);
        assert.notEqual(h.element('minet-call-status').textContent, 'Obsolete signaling mark failure');
        resume.resolve(call(10, 1)); await recovery; await settle();
        assert.equal(timers.size, 1);
        assert.equal(marks, 2);
        h.api.dispose();
    });
}

test('an incoming ringing call remains accept-ready after signaling reconnects', async () => {
    const timers = new Map(); let next = 0;
    const h = harness({
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    await h.emit('IncomingCall', call(10, 0, 2));
    h.hub.state = 'Reconnecting'; h.emit('reconnecting');
    h.hub.state = 'Connected'; await h.emit('reconnected');
    assert.equal(h.invocations.filter(value => value.method === 'ResumeCall').length, 0);
    await h.click('accept'); await settle();
    const peer = h.peers[0];
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    assert.equal(h.invocations.filter(value => value.method === 'MarkCallConnected').length, 1);
    assert.equal(timers.size, 1);
    h.api.dispose();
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

function guardedHarness(t, options = {}) {
    const timers = new Map(); let next = 0;
    const h = harness({
        ...options,
        setInterval(callback) { timers.set(++next, callback); return next; },
        clearInterval(id) { timers.delete(id); }
    });
    t.after(() => h.api.dispose());
    return Object.assign(h, { timers });
}

async function connectPeer(h) {
    const peer = h.peers.at(-1);
    peer.connectionState = 'connected'; peer.onconnectionstatechange(); await settle();
    return peer;
}

async function recoverTransport(h) {
    h.hub.state = 'Reconnecting'; h.emit('reconnecting');
    h.hub.state = 'Connected'; await h.emit('reconnected'); await settle();
}

for (const pendingOperation of ['ice', 'description', 'playback']) {
    test(`obsolete ${pendingOperation} failure cannot change a replacement peer in the same call`, async t => {
        const initialOffer = deferred(); const obsolete = deferred(); let offers = 0;
        const h = guardedHarness(t, {
            invoke: (method, args) => {
                if (method === 'ResumeCall') return call(10, 1);
                if (method !== 'RelayCallSignal') return;
                if (args[1] === 'offer' && ++offers === 1) return initialOffer.promise;
                if (args[1] === 'ice') return obsolete.promise;
            },
            remote: pendingOperation === 'description' ? () => obsolete.promise : undefined
        });
        await h.api.start(3, 'audio');
        const preparing = h.emit('CallStateChanged', call(10, 1)); await settle();
        const oldPeer = h.peers[0];
        if (pendingOperation === 'ice') {
            oldPeer.onicecandidate({ candidate: { toJSON: () => ({ candidate: 'old-peer' }) } });
        } else if (pendingOperation === 'description') {
            h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'answer', payload: '{"type":"answer","sdp":"old-peer"}' });
        } else {
            h.element('minet-call-remote-audio').play = () => {
                h.element('minet-call-remote-audio').play = () => Promise.resolve();
                return obsolete.promise;
            };
            oldPeer.ontrack({ streams: [stream()] });
        }
        await settle();
        if (pendingOperation === 'ice') assert.equal(h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === 'ice').length, 1);
        if (pendingOperation === 'description') assert.equal(oldPeer.operations.filter(value => value[0] === 'remote').length, 1);
        initialOffer.reject(new Error('Initial offer acknowledgement failed')); await preparing;
        assert.equal(oldPeer.closed, true);
        await h.click('resume-media'); await settle();
        const peer = await connectPeer(h);
        const local = h.element('minet-call-local-video').srcObject;
        const activeTimers = [...h.timers.keys()];
        assert.equal(h.peers.length, 2);
        assert.equal(activeTimers.length, 1);
        obsolete.reject(new Error(`Obsolete ${pendingOperation} failure`)); await settle();
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(h.element('minet-call-resume-media').hidden, true);
        assert.equal(peer.closed, false);
        assert.ok(local.getTracks().every(track => track.stopped === 0));
        assert.deepEqual([...h.timers.keys()], activeTimers);
    });
}

for (const signalType of ['offer', 'ice', 'answer']) {
    test(`obsolete ${signalType} relay failure cannot affect recovered signaling`, async t => {
        const relay = deferred();
        const h = guardedHarness(t, {
            invoke: (method, args) => {
                if (method === 'ResumeCall') return call(10, 1, signalType === 'answer' ? 2 : 1);
                if (method === 'RelayCallSignal' && args[1] === signalType) return relay.promise;
            }
        });
        let preparing;
        if (signalType === 'answer') {
            await h.emit('IncomingCall', call(10, 0, 2)); await h.click('accept');
            h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"accepted"}' });
        } else {
            await h.api.start(3, 'audio');
            preparing = h.emit('CallStateChanged', call(10, 1));
        }
        await settle();
        if (signalType === 'ice') h.peers[0].onicecandidate({ candidate: { toJSON: () => ({ candidate: 'old-transport' }) } });
        await settle();
        assert.equal(h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === signalType).length, 1);
        const peer = await connectPeer(h);
        const local = h.element('minet-call-local-video').srcObject;
        await recoverTransport(h);
        const activeTimers = [...h.timers.keys()];
        assert.equal(activeTimers.length, 1);
        relay.reject(new Error(`Obsolete ${signalType} relay failure`));
        if (preparing) await preparing;
        await settle();
        assert.equal(peer.closed, false);
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(h.element('minet-call-resume-media').hidden, true);
        assert.ok(local.getTracks().every(track => track.stopped === 0));
        assert.deepEqual([...h.timers.keys()], activeTimers);
        assert.equal(h.invocations.filter(value => value.method === 'EndCall').length, 0);
    });
}

test('an ICE send waiting for connection cannot cross a signaling generation', async t => {
    const h = guardedHarness(t, { invoke: method => method === 'ResumeCall' ? call(10, 1) : undefined });
    await h.api.start(3, 'audio'); await h.emit('CallStateChanged', call(10, 1));
    const peer = await connectPeer(h);
    peer.onicecandidate({ candidate: { toJSON: () => ({ candidate: 'obsolete-before-invoke' }) } });
    await recoverTransport(h);
    assert.equal(h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === 'ice').length, 0);
    assert.equal(h.element('minet-call-status').textContent, 'Connected');
    assert.equal(peer.closed, false);
});

for (const signalType of ['offer', 'ice', 'answer']) {
    test(`current ${signalType} relay failure remains visible and preserves its cleanup policy`, async t => {
        const relay = deferred();
        const h = guardedHarness(t, {
            invoke: (method, args) => method === 'RelayCallSignal' && args[1] === signalType ? relay.promise : undefined
        });
        let preparing;
        if (signalType === 'answer') {
            await h.emit('IncomingCall', call(10, 0, 2)); await h.click('accept');
            h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"current"}' });
        } else {
            await h.api.start(3, 'audio'); preparing = h.emit('CallStateChanged', call(10, 1));
        }
        await settle();
        const peer = h.peers[0];
        if (signalType === 'ice') peer.onicecandidate({ candidate: { toJSON: () => ({ candidate: 'current' }) } });
        await settle();
        assert.equal(h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === signalType).length, 1);
        const local = h.element('minet-call-local-video').srcObject;
        relay.reject(new Error(`Current ${signalType} relay failure`));
        if (preparing) await preparing;
        await settle();
        assert.equal(h.element('minet-call-status').textContent, `Current ${signalType} relay failure`);
        assert.equal(peer.closed, signalType === 'offer');
        assert.ok(local.getTracks().every(track => track.stopped === (signalType === 'offer' ? 1 : 0)));
    });
}

async function connectedCallee(h) {
    await h.emit('IncomingCall', call(10, 0, 2)); await h.click('accept');
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"initial"}' });
    await settle();
    const peer = await connectPeer(h);
    assert.equal(h.timers.size, 1);
    return peer;
}

for (const source of ['track', 'manual']) {
    test(`stale ${source} playback failure cannot overwrite a newer successful retry`, async t => {
        const obsolete = deferred(); const h = guardedHarness(t);
        const peer = await connectedCallee(h);
        h.element('minet-call-remote-audio').play = () => {
            h.element('minet-call-remote-audio').play = () => Promise.resolve();
            return obsolete.promise;
        };
        let oldRetry;
        if (source === 'track') peer.ontrack({ streams: [stream()] });
        else oldRetry = h.click('resume-media');
        await settle(); await h.click('resume-media'); await settle();
        const activeTimers = [...h.timers.keys()];
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(activeTimers.length, 1);
        obsolete.reject(new Error('Obsolete playback failure'));
        if (oldRetry) await oldRetry;
        await settle();
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(h.element('minet-call-resume-media').hidden, true);
        assert.equal(peer.closed, false);
        assert.deepEqual([...h.timers.keys()], activeTimers);
    });
}

test('newer ontrack playback owns errors within one signaling generation', async t => {
    const obsolete = deferred(); const h = guardedHarness(t);
    const peer = await connectedCallee(h);
    h.element('minet-call-remote-audio').play = () => {
        h.element('minet-call-remote-audio').play = () => Promise.resolve();
        return obsolete.promise;
    };
    peer.ontrack({ streams: [stream()] }); peer.ontrack({ streams: [stream(true)] });
    await settle(); obsolete.reject(new Error('Obsolete same-generation play')); await settle();
    assert.equal(h.element('minet-call-status').textContent, 'Connected');
    assert.equal(h.element('minet-call-resume-media').hidden, true);
});

for (const source of ['track', 'manual']) {
    test(`current ${source} playback failure remains visible`, async t => {
        const h = guardedHarness(t); const peer = await connectedCallee(h);
        h.element('minet-call-remote-audio').play = () => Promise.reject(new Error('Current playback failure'));
        if (source === 'track') peer.ontrack({ streams: [stream()] });
        else await h.click('resume-media');
        await settle();
        assert.equal(h.element('minet-call-status').textContent, source === 'track' ?
            'Audio playback was blocked. Enable media to retry.' : 'Current playback failure');
        if (source === 'track') assert.equal(h.element('minet-call-resume-media').hidden, false);
        assert.equal(peer.closed, false);
        assert.equal(h.timers.size, 1);
    });
}

for (const failed of [false, true]) {
    test(`pending SDP ${failed ? 'failure stays obsolete' : 'fulfillment still drains ICE and answers'} after same-peer recovery`, async t => {
        const description = deferred(); let descriptions = 0;
        const h = guardedHarness(t, { remote: () => ++descriptions === 2 ? description.promise : undefined });
        const peer = await connectedCallee(h);
        const answersBefore = h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === 'answer').length;
        h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"pending-renegotiation"}' });
        h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'ice', payload: '{"candidate":"same-peer-recovery"}' });
        await settle(); await recoverTransport(h);
        const activeTimers = [...h.timers.keys()];
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        if (failed) description.reject(new Error('Obsolete description failure'));
        else description.resolve();
        await settle();
        assert.equal(h.element('minet-call-status').textContent, 'Connected');
        assert.equal(peer.closed, false);
        assert.deepEqual([...h.timers.keys()], activeTimers);
        assert.ok(peer.operations.some(value => value[0] === 'ice' && value[1] === 'same-peer-recovery'));
        assert.equal(h.invocations.filter(value => value.method === 'RelayCallSignal' && value.args[1] === 'answer').length,
            answersBefore + (failed ? 0 : 1));
    });
}

test('current SDP failure remains visible without releasing connected media', async t => {
    let descriptions = 0;
    const h = guardedHarness(t, { remote: () => ++descriptions === 2 ? Promise.reject(new Error('Current SDP failure')) : undefined });
    const peer = await connectedCallee(h);
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'offer', payload: '{"type":"offer","sdp":"current-renegotiation"}' });
    await settle();
    assert.equal(h.element('minet-call-status').textContent, 'Current SDP failure');
    assert.equal(peer.closed, false);
    assert.equal(h.timers.size, 1);
});

test('replacement peer signal drain is independent and retains its 128-item bound after old work settles', async t => {
    const initialOffer = deferred(); const oldDescription = deferred(); const newDescription = deferred();
    let offers = 0, descriptions = 0;
    const h = guardedHarness(t, {
        invoke: (method, args) => {
            if (method === 'ResumeCall') return call(10, 1);
            if (method === 'RelayCallSignal' && args[1] === 'offer' && ++offers === 1) return initialOffer.promise;
        },
        remote: () => ++descriptions === 1 ? oldDescription.promise : newDescription.promise
    });
    await h.api.start(3, 'audio');
    const preparing = h.emit('CallStateChanged', call(10, 1)); await settle();
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'answer', payload: '{"type":"answer","sdp":"obsolete"}' }); await settle();
    initialOffer.reject(new Error('Initial offer acknowledgement failed')); await preparing;
    assert.equal(h.peers[0].closed, true);
    await h.click('resume-media'); await settle();
    const peer = h.peers[1];
    h.emit('CallSignal', { callId: 10, senderId: 2, signalType: 'answer', payload: '{"type":"answer","sdp":"replacement"}' });
    const flood = prefix => {
        for (let n = 0; n < 300; n++) h.emit('CallSignal', {
            callId: 10, senderId: 2, signalType: 'ice', payload: JSON.stringify({ candidate: `${prefix}-${n}` })
        });
    };
    flood('before-old-settles'); await settle();
    assert.equal(peer.operations.filter(value => value[0] === 'remote').length, 1);
    oldDescription.resolve(); await settle(); flood('after-old-settles'); await settle();
    newDescription.resolve(); await settle();
    assert.equal(peer.operations.filter(value => value[0] === 'ice').length, 127);
    assert.ok(peer.operations.filter(value => value[0] === 'ice').every(value => value[1].startsWith('before-old-settles-')));
    assert.equal(peer.closed, false);
});
