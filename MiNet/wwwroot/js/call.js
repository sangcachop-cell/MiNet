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
            call, stopped: false, localStream: null, remoteStream: null, peer: null,
            mediaPromise: null, peerPromise: null, mediaVersion: 0, iceAbort: null,
            candidates: [], signals: [], signalQueue: Promise.resolve(), pendingSignals: 0, connected: false,
            accepting: false, ending: false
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
        localVideo.hidden = !video(call) || !session.localStream;
        remoteVideo.hidden = !video(call) || !session.remoteStream;
        muteButton.textContent = session.localStream?.getAudioTracks()[0]?.enabled === false ? 'Unmute' : 'Mute';
        cameraButton.textContent = session.localStream?.getVideoTracks()[0]?.enabled === false ? 'Turn camera on' : 'Turn camera off';
    }

    function stopHeartbeat(session) {
        if (session.heartbeat) clearInterval(session.heartbeat);
        session.heartbeat = null;
    }

    function startHeartbeat(session, pc) {
        stopHeartbeat(session);
        if (!ownsPeer(session, pc) || pc.connectionState !== 'connected') return;
        session.heartbeat = setInterval(() => {
            if (!ownsPeer(session, pc) || pc.connectionState !== 'connected') {
                stopHeartbeat(session);
                return;
            }
            if (connection?.state === window.signalR.HubConnectionState.Connected) {
                connection.invoke('HeartbeatCall', session.call.id).catch(error => showError(error, session));
            }
        }, 5000);
    }

    function releaseMedia(session) {
        stopHeartbeat(session);
        session.mediaVersion++;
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
            connection = new window.signalR.HubConnectionBuilder()
                .withUrl('/callHub').withAutomaticReconnect([0, 2000, 5000, 10000]).build();
            connection.on('IncomingCall', call => handleState(call).catch(showError));
            connection.on('CallStateChanged', call => handleState(call).catch(showError));
            connection.on('CallSignal', receiveSignal);
            connection.onreconnecting(() => {
                if (current) status.textContent = 'Reconnecting…';
            });
            connection.onreconnected(async () => {
                const session = current;
                if (!live(session) || terminal(session.call) || (session.call.status === 0 && !caller(session.call))) return;
                try {
                    const resumed = await connection.invoke('ResumeCall', session.call.id);
                    if (!live(session)) return;
                    await handleState(resumed);
                } catch (error) {
                    showError(error, session);
                    if (live(session)) finish(session);
                }
            });
            connection.onclose(() => {
                const session = current;
                if (!session) return;
                finish(session);
                showError(new Error('Call connection lost. Please call again.'));
            });
        }
        if (connectionStart) await connectionStart;
        else if (connection.state === window.signalR.HubConnectionState.Disconnected) {
            const pending = connection.start();
            connectionStart = pending;
            try { await pending; }
            finally { if (connectionStart === pending) connectionStart = null; }
        }
        if (disposed || connection.state !== window.signalR.HubConnectionState.Connected) {
            throw new Error('The call connection is reconnecting. Please try again.');
        }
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
        await ensureConnection();
        if (live(session)) await connection.invoke('RelayCallSignal', session.call.id, type, JSON.stringify(value));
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
                remoteAudio.play().catch(() => {
                    if (live(session)) status.textContent = 'Audio playback was blocked. Enable media to retry.';
                    if (live(session)) resumeButton.hidden = false;
                });
                remoteVideo.play().catch(() => {});
            };
            pc.onicecandidate = event => {
                if (ownsPeer(session, pc) && event.candidate) sendSignal(session, 'ice', event.candidate.toJSON()).catch(error => showError(error, session));
            };
            pc.onconnectionstatechange = () => {
                if (!ownsPeer(session, pc)) return;
                render(session);
                if (pc.connectionState === 'connected' && !session.connected) {
                    session.connected = true;
                    connection.invoke('MarkCallConnected', session.call.id).then(() => startHeartbeat(session, pc)).catch(error => {
                        if (live(session)) session.connected = false;
                        showError(error, session);
                    });
                } else if (pc.connectionState === 'failed') {
                    stopHeartbeat(session);
                    terminate(session).catch(error => showError(error, session));
                    finish(session);
                    showError(new Error('Media connection failed. Please call again.'));
                } else if (pc.connectionState === 'disconnected') {
                    stopHeartbeat(session);
                    status.textContent = 'Media connection interrupted. Reconnecting…';
                } else if (pc.connectionState === 'connected') {
                    startHeartbeat(session, pc);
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
        for (const signal of session.signals.splice(0)) {
            session.signalQueue = session.signalQueue.then(() => {
                if (session.mediaVersion === version) return processSignal(session, signal);
            }).catch(error => showError(error, session)).finally(() => {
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
        if (call.id <= 0) return;
        await ensureConnection();
        const method = call.status === 0 ? (caller(call) ? 'CancelCall' : 'DeclineCall') : 'EndCall';
        try { await connection.invoke(method, call.id); }
        catch (error) {
            if (method !== 'CancelCall') throw error;
            await connection.invoke('EndCall', call.id);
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
            await ensureConnection();
            if (!live(session)) return;
            const resumed = await connection.invoke('ResumeCall', session.call.id);
            if (!live(session)) return;
            await handleState(resumed);
            if (live(session) && session.remoteStream) await remoteAudio.play();
        } catch (error) { showError(error, session); }
    }

    async function endCall() {
        const session = current;
        if (!session || session.ending) return;
        session.ending = true;
        finish(session);
        try { await terminate(session); }
        catch (error) { showError(error); }
    }

    function dispose() {
        if (disposed) return;
        const session = current;
        if (session && connection?.state === window.signalR?.HubConnectionState.Connected && session.call.id > 0) {
            const method = session.call.status === 0 ? (caller(session.call) ? 'CancelCall' : 'DeclineCall') : 'EndCall';
            connection.invoke(method, session.call.id).catch(() => {});
        }
        if (session) finish(session);
        disposed = true;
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
    window.addEventListener('pagehide', dispose, { once: true });
    window.MiNetCall = Object.freeze({ start: startCall, dispose });
    ensureConnection().catch(showError);
})();
