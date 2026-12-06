import 'package:flutter/foundation.dart';

import '../../../core/network/api_exception.dart';
import '../models/story_models.dart';
import '../services/stories_repository.dart';

class StoriesProvider extends ChangeNotifier {
  final StoriesRepository _repository;
  final DateTime Function() _now;
  List<StoryItem> _items = [];
  final Map<int, int> _createdVersions = {};
  final Set<int> _deleted = {};
  final Set<int> _deleting = {};
  int _userId = 0;
  int _epoch = -1;
  int _generation = 0;
  int _version = 0;
  bool _disposed = false;
  bool isLoading = false;
  bool isCreating = false;
  bool hasLoaded = false;
  String? errorMessage;

  StoriesProvider({
    required StoriesRepository repository,
    DateTime Function()? now,
  }) : _repository = repository,
       _now = now ?? DateTime.now;

  int get sessionGeneration => _generation;
  bool get hasSession => _userId > 0 && _repository.sessionEpoch == _epoch;
  List<StoryItem> get items => hasSession
      ? List.unmodifiable(
          _items.where((story) => story.expiresAt.isAfter(_now())),
        )
      : const [];
  bool isDeleting(int id) => _deleting.contains(id);
  bool canDelete(StoryItem story) =>
      hasSession && story.isOwner && story.author.id == _userId;
  StoryItem? find(int id) {
    if (!hasSession) return null;
    for (final story in items) {
      if (story.id == id) return story;
    }
    return null;
  }

  void setSession(int userId, int epoch) {
    if (_userId == userId && _epoch == epoch) return;
    _userId = userId;
    _epoch = epoch;
    _generation++;
    _items = [];
    _createdVersions.clear();
    _deleted.clear();
    _deleting.clear();
    _version = 0;
    isLoading = false;
    isCreating = false;
    hasLoaded = false;
    errorMessage = null;
    _notify();
  }

  bool _current(int generation) =>
      !_disposed && generation == _generation && hasSession;

  Future<void> load() async {
    if (!hasSession || isLoading || _disposed) return;
    final generation = _generation;
    final version = _version;
    isLoading = true;
    errorMessage = null;
    _notify();
    try {
      final result = await _repository.getStories();
      if (!_current(generation)) return;
      final merged = {for (final story in result) story.id: story};
      for (final story in _items) {
        if ((_createdVersions[story.id] ?? 0) > version)
          merged[story.id] = story;
      }
      _items = merged.values
          .where((story) => !_deleted.contains(story.id))
          .toList();
      _sort();
      hasLoaded = true;
    } catch (error) {
      if (!_current(generation)) return;
      errorMessage = error is ApiException
          ? error.message
          : 'Unable to load stories. Please try again.';
    } finally {
      if (_current(generation)) {
        isLoading = false;
        _notify();
      }
    }
  }

  Future<bool> create({
    required List<int> bytes,
    required String fileName,
  }) async {
    if (!hasSession || isCreating || _disposed) return false;
    final generation = _generation;
    isCreating = true;
    _notify();
    try {
      final story = await _repository.createStory(
        bytes: bytes,
        fileName: fileName,
      );
      if (!_current(generation)) return false;
      _createdVersions[story.id] = ++_version;
      _items.removeWhere((item) => item.id == story.id);
      _items.add(story);
      _sort();
      return true;
    } catch (_) {
      if (!_current(generation)) return false;
      rethrow;
    } finally {
      if (_current(generation)) {
        isCreating = false;
        _notify();
      }
    }
  }

  Future<bool> delete(StoryItem story) async {
    if (!canDelete(story) || _deleting.contains(story.id) || _disposed)
      return false;
    final generation = _generation;
    _deleting.add(story.id);
    _notify();
    try {
      await _repository.deleteStory(story.id);
      if (!_current(generation)) return false;
      _deleted.add(story.id);
      _createdVersions.remove(story.id);
      _items.removeWhere((item) => item.id == story.id);
      return true;
    } catch (error) {
      if (!_current(generation)) return false;
      if (error is ApiException && error.statusCode == 404) {
        _deleted.add(story.id);
        _items.removeWhere((item) => item.id == story.id);
        return true;
      }
      rethrow;
    } finally {
      if (_current(generation)) {
        _deleting.remove(story.id);
        _notify();
      }
    }
  }

  void _sort() => _items.sort((a, b) {
    final byDate = b.dateCreated.compareTo(a.dateCreated);
    return byDate != 0 ? byDate : b.id.compareTo(a.id);
  });

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _generation++;
    super.dispose();
  }
}
