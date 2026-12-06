(() => {
    'use strict';
    const root = document.getElementById('minet-call-root');
    if (!root) return;

    const userId = Number(root.dataset.currentUserId);
    const dialog = document.getElementById('minet-call-dialog');
    const title = document.getElementById('minet-call-title');
    const status = document.getElementById('minet-call-status');
    const errorNotice = document.getElementById('minet-call-error');
    const localVideo = document.getElementById('minet-call-local-video');
    const remoteVideo = document.getElementById('minet-call-remote-video');
    const remoteAudio = document.getElementById('minet-call-remote-audio');
    const mediaBox = document.getElementById('minet-call-media');
    const audioCard = document.getElementById('minet-call-audio-card');
    const audioName = document.getElementById('minet-call-audio-name');
    const audioState = document.getElementById('minet-call-audio-state');
    const acceptButton = document.getElementById('minet-call-accept');
    const declineButton = document.getElementById('minet-call-decline');
    const resumeButton = document.getElementById('minet-call-resume-media');
    const muteButton = document.getElementById('minet-call-mute');
    const cameraButton = document.getElementById('minet-call-camera');
    const endButton = document.getElementById('minet-call-end');
    const terminalCalls = new Set();
    let connection;
    let connectionStart;
    let current;
    let disposed = false;
    let restorePending = false;
    let pageVersion = 0;

    const terminal = call => !call || call.status >= 3;
    const caller = call => call.initiatedByUserId === userId;
    const video = call => call.kind === 1;
    const live = session => !!session && !disposed && current === session && !session.stopped;
    const ownsPeer = (session, pc) => live(session) && session.peer === pc;
    const stopStream = stream => stream?.getTracks().forEach(track => track.stop());

    function showError(error, session) {
        if (disposed || (session && !live(session))) return;
        const message = error?.message || 'The call could not be completed.';
        if (current && dialog.open) status.textContent = message;
        else if (errorNotice) {
            errorNotice.textContent = message;
            errorNotice.hidden = false;
        }
    }

    function createSession(call) {
        return {
            call, pageVersion, stopped: false, localStream: null, remoteStream: null, peer: null,
            mediaPromise: null, peerPromise: null, mediaVersion: 0, iceAbort: null,
            candidates: [], signals: [], signalQueue: Promise.resolve(), pendingSignals: 0, connected: false,
            accepting: false, ending: false, resuming: false, connectionVersion: 0, mediaConnectionVersion: 0, peerState: null
        };
    }

    function render(session) {
        if (!live(session)) return;
        const call = session.call;
        if (!dialog.open) dialog.showModal();
        if (errorNotice) errorNotice.hidden = true;
        const name = (call.participants || []).find(p => p.userId !== userId)?.name || 'MiNet user';
        title.textContent = `${video(call) ? 'Video' : 'Audio'} call with ${name}`;
        const ringing = call.status === 0;
        const invited = ringing && !caller(call);
        const mediaState = session.peer?.connectionState;
        status.textContent = invited ? 'Incoming call' : ringing ? 'Calling…' : mediaState === 'connected' ? 'Connected' :
            mediaState === 'disconnected' ? 'Media connection interrupted. Reconnecting…' : 'Connecting media…';
        acceptButton.hidden = !invited;
        acceptButton.disabled = session.accepting || session.ending;
        declineButton.hidden = !invited;
        declineButton.disabled = session.ending;
        endButton.hidden = invited;
        endButton.textContent = ringing ? 'Cancel call' : 'End call';
        muteButton.hidden = !session.localStream;
        cameraButton.hidden = !session.localStream || !video(call);
        resumeButton.hidden = ringing || !!session.localStream || !!session.mediaPromise;
        resumeButton.textContent = video(call) ? 'Enable microphone and camera' : 'Enable microphone';
        const isVideo = video(call);
        if (mediaBox) mediaBox.hidden = !isVideo;
        if (audioCard) audioCard.hidden = isVideo;
        if (audioName) audioName.textContent = name;
        if (audioState) audioState.textContent = status.textContent;
        localVideo.hidden = !isVideo || !session.localStream;
        remoteVideo.hidden = !isVideo || !session.remoteStream;
        muteButton.textContent = session.localStream?.getAudioTracks()[0]?.enabled === false ? 'Unmute' : 'Mute';
        cameraButton.textContent = session.localStream?.getVideoTracks()[0]?.enabled === false ? 'Turn camera on' : 'Turn camera off';
    }

    function stopHeartbeat(session) {
        if (session.heartbeat != null) clearInterval(session.heartbeat);
        session.heartbeat = null;
    }

    function startHeartbeat(session, pc) {
        if (!ownsPeer(session, pc) || pc.connectionState !== 'connected' || session.resuming) return;
        stopHeartbeat(session);
        const connectionVersion = session.connectionVersion;
        const mediaVersion = session.mediaConnectionVersion;
        let busy = false;
        const currentHeartbeat = () => ownsPeer(session, pc) && session.heartbeat === timer &&
            session.connectionVersion === connectionVersion && session.mediaConnectionVersion === mediaVersion &&
            !session.resuming && pc.connectionState === 'connected' &&
            connection?.state === window.signalR.HubConnectionState.Connected;
        const timer = setInterval(() => {
            if (!currentHeartbeat()) {
                if (session.heartbeat === timer) stopHeartbeat(session);
                return;
            }
            if (busy) return;
            busy = true;
            connection.invoke('HeartbeatCall', session.call.id).catch(error => {
                if (currentHeartbeat()) showError(error, session);
            }).finally(() => { busy = false; });
        }, 5000);
        session.heartbeat = timer;
    }

    function confirmMediaConnection(session, pc) {
        if (!ownsPeer(session, pc) || pc.connectionState !== 'connected' || session.resuming || session.connected ||
            connection?.state !== window.signalR.HubConnectionState.Connected) return;
        const connectionVersion = session.connectionVersion;
        const mediaVersion = session.mediaConnectionVersion;
        const currentConfirmation = () => ownsPeer(session, pc) && session.connectionVersion === connectionVersion &&
            session.mediaConnectionVersion === mediaVersion && !session.resuming && pc.connectionState === 'connected' &&
            connection?.state === window.signalR.HubConnectionState.Connected;
        session.connected = true;
        connection.invoke('MarkCallConnected', session.call.id).then(() => {
            if (currentConfirmation()) startHeartbeat(session, pc);
        }).catch(error => {
            if (!currentConfirmation()) return;
            session.connected = false;
            showError(error, session);
        });
    }

    async function resumeSession(session, hub, finishOnFailure = false) {
        const version = ++session.connectionVersion;
        session.resuming = true;
        session.connected = false;
        stopHeartbeat(session);
        const currentRecovery = () => live(session) && connection === hub && session.connectionVersion === version &&
            hub.state === window.signalR.HubConnectionState.Connected;
        try {
            const resumed = await hub.invoke('ResumeCall', session.call.id);
            if (!currentRecovery()) return false;
            session.resuming = false;
            await handleState(resumed);
            if (!currentRecovery()) return false;
            if (session.peer) confirmMediaConnection(session, session.peer);
            return true;
        } catch (error) {
            if (currentRecovery()) {
                showError(error, session);
                if (finishOnFailure) finish(session);
            }
            return false;
        } finally {
            if (currentRecovery()) session.resuming = false;
        }
    }

    function releaseMedia(session) {
        stopHeartbeat(session);
        session.mediaVersion++;
        session.mediaConnectionVersion++;
        session.peerState = null;
        session.iceAbort?.abort();
        session.iceAbort = null;
        if (session.peer) {
            session.peer.ontrack = null;
            session.peer.onicecandidate = null;
            session.peer.onconnectionstatechange = null;
            session.peer.close();
            session.peer = null;
        }
        stopStream(session.localStream);
        stopStream(session.remoteStream);
        session.localStream = null;
        session.remoteStream = null;
        session.mediaPromise = null;
        session.peerPromise = null;
        session.connected = false;
        session.candidates = [];
        session.signals = [];
        session.signalQueue = Promise.resolve();
        session.pendingSignals = 0;
        if (current === session) {
            localVideo.srcObject = null;
            remoteVideo.srcObject = null;
            remoteAudio.srcObject = null;
            localVideo.hidden = true;
            remoteVideo.hidden = true;
        }
    }

    function rememberTerminal(id) {
        if (id > 0) terminalCalls.add(id);
        if (terminalCalls.size > 100) terminalCalls.delete(terminalCalls.values().next().value);
    }

    function finish(session) {
        if (!session) return;
        session.stopped = true;
        rememberTerminal(session.call.id);
        releaseMedia(session);
        if (current !== session) return;
        current = null;
        if (dialog.open) dialog.close();
    }

    async function ensureConnection() {
        if (disposed) throw new Error('The call page is closed.');
        if (!window.signalR) throw new Error('Calling could not be loaded. Reload the page and try again.');
        if (!connection) {
            const hub = connection = new window.signalR.HubConnectionBuilder()
                .withUrl('/callHub').withAutomaticReconnect([0, 2000, 5000, 10000]).build();
            const active = () => !disposed && connection === hub;
            hub.on('IncomingCall', call => { if (active()) return handleState(call).catch(showError); });
            hub.on('CallStateChanged', call => { if (active()) return handleState(call).catch(showError); });
            hub.on('CallSignal', signal => { if (active()) receiveSignal(signal); });
            hub.onreconnecting(() => {
                const session = current;
                if (!active() || !live(session)) return;
                session.connectionVersion++;
                session.resuming = true;
                session.connected = false;
                stopHeartbeat(session);
                status.textContent = 'Reconnecting…';
            });
            hub.onreconnected(async () => {
                const session = current;
                if (!active() || !live(session) || terminal(session.call)) return;
                if (session.call.status === 0 && !caller(session.call)) {
                    session.resuming = false;
                    return;
                }
                await resumeSession(session, hub, true);
            });
            hub.onclose(() => {
                const session = current;
                if (!active() || !session) return;
                finish(session);
                showError(new Error('Call connection lost. Please call again.'));
            });
        }
        const hub = connection;
        if (connectionStart) await connectionStart;
        else if (hub.state === window.signalR.HubConnectionState.Disconnected) {
            const pending = hub.start();
            connectionStart = pending;
            try { await pending; }
            finally { if (connectionStart === pending) connectionStart = null; }
        }
        if (disposed || connection !== hub) {
            if (hub.state !== window.signalR.HubConnectionState.Disconnected) hub.stop().catch(() => {});
            throw new Error('The call page is closed.');
        }
        if (hub.state !== window.signalR.HubConnectionState.Connected) {
            throw new Error('The call connection is reconnecting. Please try again.');
        }
        return hub;
    }

    function connectPage() {
        const version = pageVersion;
        ensureConnection().catch(error => { if (pageVersion === version) showError(error); });
    }

    async function prepareMedia(session) {
        if (!live(session)) return null;
        if (session.localStream) return session.localStream;
        if (session.mediaPromise) return session.mediaPromise;
        if (!navigator.mediaDevices?.getUserMedia || !window.RTCPeerConnection) {
            throw new Error('Calling requires a supported browser and a secure connection.');
        }
        const version = session.mediaVersion;
        const pending = navigator.mediaDevices.getUserMedia({ audio: true, video: video(session.call) });
        session.mediaPromise = pending;
        try {
            const stream = await pending;
            if (!live(session) || session.mediaVersion !== version) {
                stopStream(stream);
                return null;
            }
            session.localStream = stream;
            localVideo.srcObject = stream;
            render(session);
            return stream;
        } finally {
            if (session.mediaPromise === pending) session.mediaPromise = null;
        }
    }

    async function sendSignal(session, type, value) {
        if (!live(session) || !session.peer || terminal(session.call)) return;
        const pc = session.peer;
        const version = session.connectionVersion;
        const currentSignal = () => ownsPeer(session, pc) && session.connectionVersion === version;
        try {
            const hub = await ensureConnection();
            if (currentSignal()) await hub.invoke('RelayCallSignal', session.call.id, type, JSON.stringify(value));
        } catch (error) {
            if (currentSignal()) throw error;
        }
    }

    async function playRemoteAudio(session, pc, showBlocked = false) {
        if (!ownsPeer(session, pc)) return;
        const version = session.connectionVersion;
        const attempt = session.playbackAttempt = {};
        try { await remoteAudio.play(); }
        catch (error) {
            if (!ownsPeer(session, pc) || session.connectionVersion !== version || session.playbackAttempt !== attempt) return;
            if (showBlocked) {
                status.textContent = 'Audio playback was blocked. Enable media to retry.';
                resumeButton.hidden = false;
            } else showError(error, session);
        }
    }

    async function ensurePeer(session) {
        if (!live(session) || !session.localStream || session.call.status === 0) return null;
        if (session.peer) return session.peer;
        if (session.peerPromise) return session.peerPromise;
        const version = session.mediaVersion;
        const pending = (async () => {
            session.iceAbort = new AbortController();
            const response = await fetch('/Calls/IceServers', {
                credentials: 'same-origin', cache: 'no-store', signal: session.iceAbort.signal
            });
            if (!live(session) || session.mediaVersion !== version) return null;
            if (!response.ok) throw new Error('Call network settings could not be loaded.');
            const iceServers = await response.json();
            if (!live(session) || session.mediaVersion !== version) return null;
            const pc = new window.RTCPeerConnection({ iceServers });
            session.peer = pc;
            session.remoteStream = new MediaStream();
            remoteVideo.srcObject = session.remoteStream;
            remoteVideo.muted = true;
            remoteAudio.srcObject = session.remoteStream;
            session.localStream.getTracks().forEach(track => pc.addTrack(track, session.localStream));
            pc.ontrack = event => {
                if (!ownsPeer(session, pc)) return;
                const tracks = event.streams[0]?.getTracks() || [event.track];
                tracks.forEach(track => {
                    if (!session.remoteStream.getTracks().some(existing => existing.id === track.id)) session.remoteStream.addTrack(track);
                });
                remoteVideo.hidden = !video(session.call);
                playRemoteAudio(session, pc, true);
                remoteVideo.play().catch(() => {});
            };
            pc.onicecandidate = event => {
                if (ownsPeer(session, pc) && event.candidate) sendSignal(session, 'ice', event.candidate.toJSON()).catch(error => showError(error, session));
            };
            pc.onconnectionstatechange = () => {
                if (!ownsPeer(session, pc)) return;
                if (session.peerState !== pc.connectionState) {
                    session.peerState = pc.connectionState;
                    session.mediaConnectionVersion++;
                    session.connected = false;
                    stopHeartbeat(session);
                }
                render(session);
                if (pc.connectionState === 'connected') {
                    confirmMediaConnection(session, pc);
                } else if (pc.connectionState === 'failed') {
                    terminate(session).catch(error => showError(error, session));
                    finish(session);
                    showError(new Error('Media connection failed. Please call again.'));
                } else if (pc.connectionState === 'disconnected') {
                    status.textContent = 'Media connection interrupted. Reconnecting…';
                }
            };
            if (caller(session.call)) {
                const offer = await pc.createOffer();
                if (!ownsPeer(session, pc)) return null;
                await pc.setLocalDescription(offer);
                if (ownsPeer(session, pc)) await sendSignal(session, 'offer', pc.localDescription.toJSON());
            }
            return ownsPeer(session, pc) ? pc : null;
        })();
        session.peerPromise = pending;
        try { return await pending; }
        catch (error) {
            if (live(session) && session.mediaVersion === version) releaseMedia(session);
            throw error;
        } finally {
            if (session.peerPromise === pending) session.peerPromise = null;
        }
    }

    async function processSignal(session, signal) {
        if (!live(session)) return;
        const pc = await ensurePeer(session);
        if (!pc || !ownsPeer(session, pc)) return;
        const value = JSON.parse(signal.payload);
        if ((signal.signalType === 'offer' && caller(session.call)) ||
            (signal.signalType === 'answer' && !caller(session.call))) return;
        if (signal.signalType === 'offer' || signal.signalType === 'answer') {
            await pc.setRemoteDescription(new RTCSessionDescription(value));
            if (!ownsPeer(session, pc)) return;
            for (const candidate of session.candidates.splice(0)) {
                if (!ownsPeer(session, pc)) return;
                await pc.addIceCandidate(new RTCIceCandidate(candidate));
            }
            if (signal.signalType === 'offer') {
                const answer = await pc.createAnswer();
                if (!ownsPeer(session, pc)) return;
                await pc.setLocalDescription(answer);
                if (ownsPeer(session, pc)) await sendSignal(session, 'answer', pc.localDescription.toJSON());
            }
        } else if (signal.signalType === 'ice') {
            if (pc.remoteDescription) await pc.addIceCandidate(new RTCIceCandidate(value));
            else if (session.candidates.length < 128) session.candidates.push(value);
        }
    }

    function drainSignals(session) {
        if (!live(session) || !session.localStream || session.call.status === 0) return;
        const version = session.mediaVersion;
        const connectionVersion = session.connectionVersion;
        for (const signal of session.signals.splice(0)) {
            session.signalQueue = session.signalQueue.then(() => {
                if (session.mediaVersion === version) return processSignal(session, signal);
            }).catch(error => {
                if (session.mediaVersion === version && session.connectionVersion === connectionVersion) showError(error, session);
            }).finally(() => {
                if (session.mediaVersion === version) session.pendingSignals--;
            });
        }
    }

    function receiveSignal(signal) {
        const session = current;
        if (!session || !live(session) || signal.callId !== session.call.id || signal.senderId === userId) return;
        if (session.pendingSignals >= 128) return;
        session.pendingSignals++;
        session.signals.push(signal);
        drainSignals(session);
    }

    async function handleState(call) {
        if (disposed || !call || !Number.isInteger(call.id) || call.id <= 0) return;
        if (terminal(call)) {
            rememberTerminal(call.id);
            if (current?.call.id === call.id) finish(current);
            return;
        }
        if (terminalCalls.has(call.id)) return;
        let session = current;
        if (session && session.call.id !== call.id) {
            const pendingStart = session.call.id === 0 && caller(call) &&
                session.call.conversationId === call.conversationId && session.call.kind === call.kind;
            if (!pendingStart) return;
        }
        if (!session) { session = createSession(call); current = session; }
        if (call.status < session.call.status) return;
        session.call = call;
        render(session);
        if (call.status > 0 && session.localStream) {
            try { await ensurePeer(session); drainSignals(session); }
            catch (error) { if (live(session)) render(session); showError(error, session); }
        }
    }

    async function terminate(session, call = session.call) {
        if (call.id <= 0 || session.pageVersion !== pageVersion) return;
        const hub = await ensureConnection();
        if (session.pageVersion !== pageVersion) return;
        const method = call.status === 0 ? (caller(call) ? 'CancelCall' : 'DeclineCall') : 'EndCall';
        try { await hub.invoke(method, call.id); }
        catch (error) {
            if (method !== 'CancelCall') throw error;
            if (session.pageVersion === pageVersion) await hub.invoke('EndCall', call.id);
        }
    }

    async function startCall(conversationId, kind) {
        if (disposed) throw new Error('The call page is closed.');
        if (current) throw new Error('You already have an active call.');
        if (!Number.isInteger(conversationId) || conversationId <= 0 || !['audio', 'video'].includes(kind)) throw new Error('Invalid call request.');
        const session = createSession({ id: 0, conversationId, initiatedByUserId: userId, kind: kind === 'video' ? 1 : 0, status: 0, participants: [] });
        current = session;
        render(session);
        try {
            if (!await prepareMedia(session) || !live(session)) return;
            await ensureConnection();
            if (!live(session)) return;
            const created = await connection.invoke('StartCall', conversationId, session.call.kind);
            if (!live(session)) {
                if (session.pageVersion !== pageVersion) return;
                rememberTerminal(created.id);
                await terminate(session, created);
                return;
            }
            await handleState(created);
        } catch (error) {
            if (!live(session)) return;
            finish(session);
            throw error;
        }
    }

    async function acceptCall() {
        const session = current;
        if (!session || session.call.status !== 0 || caller(session.call) || session.accepting) return;
        session.accepting = true;
        render(session);
        try {
            if (!await prepareMedia(session) || !live(session)) return;
            await ensureConnection();
            if (!live(session)) return;
            const accepted = await connection.invoke('AcceptCall', session.call.id);
            if (!live(session)) { await terminate(session, accepted); return; }
            await handleState(accepted);
        } catch (error) {
            if (live(session)) { releaseMedia(session); render(session); showError(error, session); }
        } finally {
            session.accepting = false;
            if (live(session)) acceptButton.disabled = false;
        }
    }

    async function resumeMedia() {
        const session = current;
        if (!session || session.call.status === 0) return;
        try {
            if (!await prepareMedia(session) || !live(session)) return;
            const hub = await ensureConnection();
            if (!live(session)) return;
            const resumed = await resumeSession(session, hub);
            if (resumed && live(session) && session.remoteStream) await playRemoteAudio(session, session.peer);
        } catch (error) { showError(error, session); }
    }

    async function endCall() {
        const session = current;
        if (!session || session.ending) return;
        session.ending = true;
        finish(session);
        try { await terminate(session); }
        catch (error) { if (session.pageVersion === pageVersion) showError(error); }
    }

    function dispose() {
        restorePending = false;
        if (disposed) return;
        const session = current;
        if (session && connection?.state === window.signalR?.HubConnectionState.Connected && session.call.id > 0) {
            const method = session.call.status === 0 ? (caller(session.call) ? 'CancelCall' : 'DeclineCall') : 'EndCall';
            connection.invoke(method, session.call.id).catch(() => {});
        }
        if (session) finish(session);
        disposed = true;
        pageVersion++;
        connection?.stop().catch(() => {});
    }

    acceptButton.addEventListener('click', () => acceptCall().catch(showError));
    declineButton.addEventListener('click', () => endCall().catch(showError));
    resumeButton.addEventListener('click', () => resumeMedia().catch(showError));
    endButton.addEventListener('click', () => endCall().catch(showError));
    muteButton.addEventListener('click', () => {
        const track = current?.localStream?.getAudioTracks()[0];
        if (track) { track.enabled = !track.enabled; render(current); }
    });
    cameraButton.addEventListener('click', () => {
        const track = current?.localStream?.getVideoTracks()[0];
        if (track) { track.enabled = !track.enabled; render(current); }
    });
    dialog.addEventListener('cancel', event => { event.preventDefault(); endCall().catch(showError); });
    document.addEventListener('click', event => {
        const button = event.target.closest('[data-call-kind][data-conversation-id]');
        if (!button) return;
        event.preventDefault();
        startCall(Number(button.dataset.conversationId), button.dataset.callKind).catch(showError);
    });
    document.addEventListener('submit', event => {
        if (event.target.action && new URL(event.target.action, window.location.href).pathname === '/Authentication/Logout') dispose();
    });
    window.addEventListener('pagehide', event => {
        if (!event.persisted) restorePending = false;
        if (disposed) return;
        dispose();
        restorePending = event.persisted === true;
    });
    window.addEventListener('pageshow', event => {
        if (!event.persisted || !restorePending) return;
        restorePending = false;
        disposed = false;
        connection = null;
        connectionStart = null;
        connectPage();
    });
    window.MiNetCall = Object.freeze({ start: startCall, dispose });
    connectPage();
})();
