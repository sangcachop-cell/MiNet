import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/realtime/push_notification_service.dart';

void main() {
  group('PushNotificationPayload', () {
    test(
      'parses MiNet backend FCM data keys (type, notificationId, postId)',
      () {
        final payload = PushNotificationPayload.fromData(
          const {'type': 'Comment', 'notificationId': '42', 'postId': '105'},
          title: 'MiNet',
          body: 'Tuan commented on your post',
        );

        expect(payload.title, 'MiNet');
        expect(payload.body, 'Tuan commented on your post');
        expect(payload.type, 'Comment');
        expect(payload.notificationId, 42);
        expect(payload.postId, 105);
      },
    );

    test('parses conversationId for chat message pushes', () {
      final payload = PushNotificationPayload.fromData(const {
        'type': 'ChatMessage',
        'conversationId': '77',
        'messageId': '214',
      });

      expect(payload.type, 'ChatMessage');
      expect(payload.conversationId, 77);
    });

    test('handles missing optional fields safely', () {
      final payload = PushNotificationPayload.fromData(const {
        'type': 'FriendRequest',
      });

      expect(payload.type, 'FriendRequest');
      expect(payload.notificationId, isNull);
      expect(payload.postId, isNull);
    });
  });

  group('PushNotificationService', () {
    test(
      'no-ops safely when disabled without calling registration callbacks',
      () async {
        var registerCalls = 0;
        var unregisterCalls = 0;

        final service = PushNotificationService(
          registerToken: (_, _, _) async => registerCalls++,
          unregisterToken: (_) async => unregisterCalls++,
          enabled: false,
        );

        final initialized = await service.initialize();
        expect(initialized, isFalse);
        expect(service.isAvailable, isFalse);

        final synced = await service.syncDeviceTokenForCurrentUser();
        expect(synced, isNull);
        await service.unregisterCurrentDevice();
        await service.dispose();

        expect(registerCalls, 0);
        expect(unregisterCalls, 0);
      },
    );

    test('buffers cold-start opened payload until UI consumes it', () async {
      final service = PushNotificationService(
        registerToken: (_, _, _) async {},
        unregisterToken: (_) async {},
        enabled: false,
      );

      const payload = PushNotificationPayload(
        type: 'Like',
        notificationId: 7,
        postId: 12,
      );

      // No listener attached yet -> buffered
      service.dispatchOpenedPayload(payload);
      final consumed = service.consumePendingOpenedNotification();
      expect(consumed?.notificationId, 7);
      expect(consumed?.postId, 12);
      expect(service.consumePendingOpenedNotification(), isNull);

      await service.dispose();
    });
  });
}
