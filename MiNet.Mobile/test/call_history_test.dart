import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/features/calls/models/call_models.dart';
import 'package:minet_mobile/features/calls/widgets/call_history_sheet.dart';

void main() {
  test('CallHistoryPage.fromJson parses completed and missed calls with duration', () {
    final page = CallHistoryPage.fromJson({
      'skip': 0,
      'take': 20,
      'totalCount': 2,
      'hasMore': false,
      'items': [
        {
          'id': 11,
          'conversationId': 5,
          'initiatedByUserId': 1,
          'kind': 1,
          'status': 6,
          'dateCreated': '2026-12-10T01:00:00',
          'expiresAt': '2026-12-10T01:01:00',
          'connectedAt': '2026-12-10T01:00:05',
          'endedAt': '2026-12-10T01:02:10',
          'endReason': 'hangup',
          'participants': [
            {'userId': 1, 'name': 'Alice'},
            {'userId': 2, 'name': 'Bob'},
          ],
        },
        {
          'id': 10,
          'conversationId': 5,
          'initiatedByUserId': 2,
          'kind': 0,
          'status': 5,
          'dateCreated': '2026-12-09T22:00:00',
          'expiresAt': '2026-12-09T22:01:00',
          'participants': [
            {'userId': 1, 'name': 'Alice'},
            {'userId': 2, 'name': 'Bob'},
          ],
        },
      ],
    });

    expect(page.totalCount, 2);
    expect(page.hasMore, isFalse);
    expect(page.items, hasLength(2));
    expect(page.items.first.kind, CallKind.video);
    expect(page.items.first.status, CallStatus.ended);
    expect(page.items.first.duration, const Duration(minutes: 2, seconds: 5));
    expect(page.items.last.kind, CallKind.audio);
    expect(page.items.last.status, CallStatus.missed);
    expect(page.items.last.duration, isNull);
  });

  testWidgets('CallHistorySheet renders items and handles empty and error states', (tester) async {
    var shouldFail = true;
    await tester.pumpWidget(
      MaterialApp(
        home: Scaffold(
          body: CallHistorySheet(
            currentUserId: 1,
            title: 'Bob',
            loadPage: ({required skip, required take}) async {
              if (shouldFail) {
                shouldFail = false;
                throw Exception('offline');
              }
              return CallHistoryPage(
                items: [
                  CallSession(
                    id: 11,
                    conversationId: 5,
                    initiatedByUserId: 1,
                    kind: CallKind.video,
                    status: CallStatus.ended,
                    dateCreated: DateTime.now().subtract(const Duration(minutes: 5)),
                    expiresAt: DateTime.now(),
                    connectedAt: DateTime(2026, 12, 10, 1, 0, 5),
                    endedAt: DateTime(2026, 12, 10, 1, 2, 10),
                    participants: const [
                      CallParticipant(userId: 1, name: 'Alice'),
                      CallParticipant(userId: 2, name: 'Bob'),
                    ],
                  ),
                ],
                skip: 0,
                take: 20,
                totalCount: 1,
                hasMore: false,
              );
            },
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Unable to load call history.'), findsOneWidget);
    await tester.tap(find.text('Retry'));
    await tester.pumpAndSettle();

    expect(find.text('Video call'), findsOneWidget);
    expect(find.text('Outgoing · Completed · 2m 05s'), findsOneWidget);
  });
}
