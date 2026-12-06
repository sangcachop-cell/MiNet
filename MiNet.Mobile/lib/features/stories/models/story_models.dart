import '../../../core/utils/date_formatter.dart';

class StoryAuthor {
  final int id;
  final String name;
  final String? profilePictureUrl;

  const StoryAuthor({
    required this.id,
    required this.name,
    this.profilePictureUrl,
  });

  factory StoryAuthor.fromJson(Map<String, dynamic> json) {
    final name = json['name']?.toString().trim() ?? '';
    return StoryAuthor(
      id: _positiveId(json['id']),
      name: name.isEmpty || name.contains('@') ? 'User' : name,
      profilePictureUrl: safeStoryImagePath(json['profilePictureUrl']),
    );
  }
}

class StoryItem {
  final int id;
  final String imageUrl;
  final DateTime dateCreated;
  final DateTime expiresAt;
  final bool isOwner;
  final StoryAuthor author;

  const StoryItem({
    required this.id,
    required this.imageUrl,
    required this.dateCreated,
    required this.expiresAt,
    required this.isOwner,
    required this.author,
  });

  factory StoryItem.fromJson(Map<String, dynamic> json) {
    final imageUrl = safeStoryImagePath(json['imageUrl'], storiesOnly: true);
    final created = DateFormatter.parseServerDate(json['dateCreated']);
    final expires = DateFormatter.parseServerDate(json['expiresAt']);
    final rawAuthor = json['author'];
    if (imageUrl == null ||
        created == null ||
        expires == null ||
        !expires.isAfter(created) ||
        rawAuthor is! Map) {
      throw const FormatException('Invalid story response.');
    }
    return StoryItem(
      id: _positiveId(json['id']),
      imageUrl: imageUrl,
      dateCreated: created,
      expiresAt: expires,
      isOwner: json['isOwner'] == true,
      author: StoryAuthor.fromJson(Map<String, dynamic>.from(rawAuthor)),
    );
  }
}

int _positiveId(dynamic value) {
  final id = value is int ? value : int.tryParse(value?.toString() ?? '');
  if (id == null || id <= 0) throw const FormatException('Invalid story ID.');
  return id;
}

String? safeStoryImagePath(dynamic value, {bool storiesOnly = false}) {
  if (value is! String || value.trim().isEmpty) return null;
  final relative = '/${value.trim().replaceFirst(RegExp(r'^/+'), '')}';
  if (storiesOnly && !relative.startsWith('/images/stories/')) return null;
  return RegExp(
        r'^/images/(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.(?:jpe?g|png|gif|webp)$',
        caseSensitive: false,
      ).hasMatch(relative)
      ? relative
      : null;
}
