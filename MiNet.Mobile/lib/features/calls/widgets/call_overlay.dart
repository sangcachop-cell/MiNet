import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../call_controller.dart';
import '../models/call_models.dart';

/// App-level foreground overlay remains available on every authenticated route.
class CallOverlay extends StatelessWidget {
  final Widget child;
  const CallOverlay({super.key, required this.child});
  @override
  Widget build(BuildContext context) {
    final calls = context.watch<CallController>();
    final session = calls.session;
    final video = session?.kind == CallKind.video;
    final status = calls.isMediaConnected
        ? 'Connected'
        : switch (calls.mediaStatus) {
            CallMediaStatus.preparing => 'Preparing microphone and camera…',
            CallMediaStatus.disconnected => 'Media disconnected. Reconnecting…',
            _ =>
              calls.incomingRinging
                  ? 'Incoming ${video ? 'video' : 'audio'} call'
                  : session?.status == CallStatus.ringing
                  ? 'Ringing…'
                  : calls.hasCall && session == null
                  ? 'Preparing call…'
                  : 'Connecting media…',
          };
    final content = Stack(
      children: [
        child,
        if (calls.error != null && !calls.hasCall)
          Positioned(
            left: 12,
            right: 12,
            bottom: 12,
            child: SafeArea(
              child: Material(
                elevation: 4,
                borderRadius: BorderRadius.circular(8),
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Row(
                    children: [
                      Expanded(
                        child: Text(calls.error!, key: const Key('call-error')),
                      ),
                      if (!calls.ready)
                        TextButton(
                          onPressed: () => unawaited(calls.reconnect()),
                          child: const Text('Retry calls'),
                        ),
                      IconButton(
                        tooltip: 'Dismiss call message',
                        onPressed: calls.clearError,
                        icon: const Icon(Icons.close),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        if (calls.hasCall) ...[
          const Positioned.fill(
            child: ModalBarrier(dismissible: false, color: Colors.black54),
          ),
          Positioned.fill(
            child: SafeArea(
              child: Center(
                child: SingleChildScrollView(
                  padding: const EdgeInsets.all(16),
                  child: SizedBox(
                    width: 460,
                    child: Material(
                      borderRadius: BorderRadius.circular(12),
                      clipBehavior: Clip.antiAlias,
                      child: Padding(
                        padding: const EdgeInsets.all(20),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(
                              calls.peerName,
                              style: Theme.of(context).textTheme.titleLarge,
                              maxLines: 2,
                              overflow: TextOverflow.ellipsis,
                            ),
                            const SizedBox(height: 8),
                            Semantics(
                              liveRegion: true,
                              child: Text(
                                status,
                                key: const Key('call-status'),
                              ),
                            ),
                            if (calls.connection !=
                                CallConnectionStatus.connected)
                              const Padding(
                                padding: EdgeInsets.only(top: 8),
                                child: Text(
                                  'Signaling disconnected. Reconnecting…',
                                ),
                              ),
                            if (video && !calls.incomingRinging) ...[
                              const SizedBox(height: 12),
                              AspectRatio(
                                aspectRatio: 4 / 3,
                                child: ColoredBox(
                                  color: Colors.black,
                                  child: Stack(
                                    children: [
                                      Positioned.fill(
                                        child: calls.buildView(local: false),
                                      ),
                                      if (calls.cameraEnabled)
                                        Positioned(
                                          right: 8,
                                          bottom: 8,
                                          width: 100,
                                          height: 75,
                                          child: calls.buildView(local: true),
                                        ),
                                    ],
                                  ),
                                ),
                              ),
                            ],
                            const SizedBox(height: 16),
                            Wrap(
                              alignment: WrapAlignment.center,
                              spacing: 10,
                              runSpacing: 8,
                              children: [
                                if (calls.incomingRinging) ...[
                                  FilledButton.icon(
                                    onPressed: calls.ready && !calls.isBusy
                                        ? () => unawaited(calls.accept())
                                        : null,
                                    icon: const Icon(Icons.call),
                                    label: const Text('Accept'),
                                  ),
                                  OutlinedButton(
                                    onPressed: () => unawaited(calls.decline()),
                                    child: const Text('Decline'),
                                  ),
                                ] else ...[
                                  IconButton(
                                    tooltip: calls.microphoneEnabled
                                        ? 'Mute microphone'
                                        : 'Unmute microphone',
                                    onPressed: calls.isBusy
                                        ? null
                                        : calls.toggleMicrophone,
                                    icon: Icon(
                                      calls.microphoneEnabled
                                          ? Icons.mic
                                          : Icons.mic_off,
                                    ),
                                  ),
                                  if (video)
                                    IconButton(
                                      tooltip: calls.cameraEnabled
                                          ? 'Turn camera off'
                                          : 'Turn camera on',
                                      onPressed: calls.isBusy
                                          ? null
                                          : calls.toggleCamera,
                                      icon: Icon(
                                        calls.cameraEnabled
                                            ? Icons.videocam
                                            : Icons.videocam_off,
                                      ),
                                    ),
                                  FilledButton.icon(
                                    onPressed: () => unawaited(calls.end()),
                                    icon: const Icon(Icons.call_end),
                                    label: Text(
                                      session == null ||
                                              session.status ==
                                                  CallStatus.ringing
                                          ? 'Cancel call'
                                          : 'End call',
                                    ),
                                  ),
                                ],
                              ],
                            ),
                            const SizedBox(height: 8),
                            Text(
                              'Foreground calls only',
                              style: Theme.of(context).textTheme.bodySmall,
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
                ),
              ),
            ),
          ),
        ],
      ],
    );
    // The app builder places Call controls above the Navigator's own Overlay.
    return Overlay.wrap(child: content);
  }
}
