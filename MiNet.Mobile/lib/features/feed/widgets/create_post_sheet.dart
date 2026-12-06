import 'dart:io' show File;

import 'package:flutter/foundation.dart' show Uint8List, kIsWeb;
import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';

typedef CreatePostSubmit = Future<void> Function({
  required String content,
  String? filePath,
  List<int>? fileBytes,
  String? fileName,
});

class CreatePostSheet extends StatefulWidget {
  final CreatePostSubmit onSubmit;
  final String? initialContent;
  final bool isEditing;

  const CreatePostSheet({
    super.key,
    required this.onSubmit,
    this.initialContent,
    this.isEditing = false,
  });

  static Future<bool?> show(
    BuildContext context, {
    required CreatePostSubmit onSubmit,
    String? initialContent,
    bool isEditing = false,
  }) {
    final theme = Theme.of(context);
    return showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: theme.colorScheme.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(16)),
      ),
      builder: (_) => CreatePostSheet(
        onSubmit: onSubmit,
        initialContent: initialContent,
        isEditing: isEditing,
      ),
    );
  }

  @override
  State<CreatePostSheet> createState() => _CreatePostSheetState();
}

class _CreatePostSheetState extends State<CreatePostSheet> {
  static const Set<String> _allowedExtensions = {
    '.jpg',
    '.jpeg',
    '.png',
    '.gif',
    '.webp',
  };

  late final TextEditingController _contentController;
  final ImagePicker _imagePicker = ImagePicker();

  String? _selectedImagePath;
  Uint8List? _selectedImageBytes;
  String? _selectedImageName;
  bool _isSubmitting = false;
  String? _errorMessage;

  @override
  void initState() {
    super.initState();
    _contentController = TextEditingController(text: widget.initialContent ?? '');
    _contentController.addListener(_handleTextChanged);
  }

  @override
  void dispose() {
    _contentController.removeListener(_handleTextChanged);
    _contentController.dispose();
    super.dispose();
  }

  void _handleTextChanged() {
    if (!mounted) return;
    setState(() {});
  }

  bool get _canSubmit {
    if (_isSubmitting) return false;
    final hasText = _contentController.text.trim().isNotEmpty;
    if (widget.isEditing) return hasText;
    return hasText || _selectedImagePath != null || _selectedImageBytes != null;
  }

  void _insertCodeBlock() {
    final currentText = _contentController.text;
    final selection = _contentController.selection;
    final start = selection.isValid && selection.start >= 0
        ? selection.start
        : currentText.length;
    final end = selection.isValid && selection.end >= 0
        ? selection.end
        : currentText.length;

    final before = currentText.substring(0, start);
    final after = currentText.substring(end);
    final leadingBreak =
        before.isNotEmpty && !before.endsWith('\n') ? '\n' : '';
    const snippet = '```dart\n\n```';
    final trailingBreak =
        after.isNotEmpty && !after.startsWith('\n') ? '\n' : '';

    final inserted = '$leadingBreak$snippet$trailingBreak';
    final nextText = '$before$inserted$after';
    final cursorOffset = before.length + leadingBreak.length + '```dart\n'.length;

    _contentController.value = TextEditingValue(
      text: nextText,
      selection: TextSelection.collapsed(offset: cursorOffset),
    );
  }

  Future<void> _pickImage(ImageSource source) async {
    if (widget.isEditing || _isSubmitting) return;

    try {
      final picked = await _imagePicker.pickImage(source: source);
      if (picked == null || !mounted) return;

      final fileName = picked.name.trim().isNotEmpty
          ? picked.name.trim()
          : _basename(picked.path);

      if (!_hasAllowedExtension(fileName)) {
        setState(() {
          _errorMessage = 'Only JPG, PNG, GIF, or WEBP images are supported.';
        });
        return;
      }

      Uint8List? webBytes;
      if (kIsWeb) {
        final bytes = await picked.readAsBytes();
        if (bytes.length > AppConfig.maxUploadBytes) {
          if (!mounted) return;
          setState(() {
            _errorMessage = 'Image exceeds the 10 MB limit.';
          });
          return;
        }
        webBytes = bytes;
      } else {
        try {
          final size = await File(picked.path).length();
          if (size > AppConfig.maxUploadBytes) {
            if (!mounted) return;
            setState(() {
              _errorMessage = 'Image exceeds the 10 MB limit.';
            });
            return;
          }
        } catch (_) {
          // Proceed and let backend validate if file length is unavailable.
        }
      }

      if (!mounted) return;
      setState(() {
        _selectedImagePath = kIsWeb ? null : picked.path;
        _selectedImageBytes = webBytes;
        _selectedImageName = fileName;
        _errorMessage = null;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _errorMessage = source == ImageSource.camera
            ? 'Unable to capture photo with camera.'
            : 'Unable to pick image from gallery.';
      });
    }
  }

  void _removeImage() {
    setState(() {
      _selectedImagePath = null;
      _selectedImageBytes = null;
      _selectedImageName = null;
      _errorMessage = null;
    });
  }

  Future<void> _submit() async {
    if (!_canSubmit) return;

    setState(() {
      _isSubmitting = true;
      _errorMessage = null;
    });

    try {
      await widget.onSubmit(
        content: _contentController.text.trim(),
        filePath: widget.isEditing ? null : _selectedImagePath,
        fileBytes: widget.isEditing ? null : _selectedImageBytes,
        fileName: widget.isEditing ? null : _selectedImageName,
      );
      if (!mounted) return;
      Navigator.of(context).pop(true);
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _isSubmitting = false;
        _errorMessage = e is ApiException
            ? e.message
            : (widget.isEditing
                ? 'Unable to update post.'
                : 'Unable to publish post.');
      });
    }
  }

  static bool _hasAllowedExtension(String fileName) {
    final lower = fileName.toLowerCase();
    for (final ext in _allowedExtensions) {
      if (lower.endsWith(ext)) return true;
    }
    return false;
  }

  static String _basename(String path) {
    final normalized = path.replaceAll('\\', '/');
    final idx = normalized.lastIndexOf('/');
    return idx >= 0 ? normalized.substring(idx + 1) : normalized;
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final bottomInset = MediaQuery.viewInsetsOf(context).bottom;

    return Padding(
      padding: EdgeInsets.only(bottom: bottomInset),
      child: SingleChildScrollView(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            AppSpacing.sm,
            AppSpacing.lg,
            AppSpacing.lg,
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Center(
                child: Container(
                  width: 36,
                  height: 4,
                  decoration: BoxDecoration(
                    color: theme.colorScheme.outline,
                    borderRadius: BorderRadius.circular(2),
                  ),
                ),
              ),
              const SizedBox(height: AppSpacing.md),
              Row(
                children: [
                  Text(
                    widget.isEditing ? 'Edit post' : 'New post',
                    style: theme.textTheme.titleMedium,
                  ),
                  const Spacer(),
                  IconButton(
                    onPressed:
                        _isSubmitting ? null : () => Navigator.of(context).pop(),
                    icon: const Icon(Icons.close, size: 20),
                    tooltip: 'Close',
                  ),
                ],
              ),
              const SizedBox(height: AppSpacing.sm),
              TextField(
                controller: _contentController,
                enabled: !_isSubmitting,
                minLines: 5,
                maxLines: 10,
                maxLength: 10000,
                autofocus: true,
                style: theme.textTheme.bodyMedium?.copyWith(height: 1.5),
                decoration: const InputDecoration(
                  hintText: 'Write a post or paste a fenced code block',
                  alignLabelWithHint: true,
                  counterText: '',
                ),
              ),
              const SizedBox(height: AppSpacing.md),
              Wrap(
                spacing: AppSpacing.sm,
                runSpacing: AppSpacing.sm,
                children: [
                  OutlinedButton.icon(
                    onPressed: _isSubmitting ? null : _insertCodeBlock,
                    icon: const Icon(Icons.code, size: 17),
                    label: const Text('Insert code block'),
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size(0, 38),
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.md,
                        vertical: AppSpacing.sm,
                      ),
                    ),
                  ),
                  if (!widget.isEditing)
                    OutlinedButton.icon(
                      onPressed: _isSubmitting
                          ? null
                          : () => _pickImage(ImageSource.gallery),
                      icon: const Icon(Icons.image_outlined, size: 17),
                      label: const Text('Attach image'),
                      style: OutlinedButton.styleFrom(
                        minimumSize: const Size(0, 38),
                        padding: const EdgeInsets.symmetric(
                          horizontal: AppSpacing.md,
                          vertical: AppSpacing.sm,
                        ),
                      ),
                    ),
                  if (!widget.isEditing && !kIsWeb)
                    OutlinedButton.icon(
                      onPressed: _isSubmitting
                          ? null
                          : () => _pickImage(ImageSource.camera),
                      icon: const Icon(Icons.photo_camera_outlined, size: 17),
                      label: const Text('Camera'),
                      style: OutlinedButton.styleFrom(
                        minimumSize: const Size(0, 38),
                        padding: const EdgeInsets.symmetric(
                          horizontal: AppSpacing.md,
                          vertical: AppSpacing.sm,
                        ),
                      ),
                    ),
                ],
              ),
              if (!widget.isEditing &&
                  (_selectedImagePath != null ||
                      _selectedImageBytes != null)) ...[
                const SizedBox(height: AppSpacing.md),
                Container(
                  padding: const EdgeInsets.all(AppSpacing.sm),
                  decoration: BoxDecoration(
                    color: theme.colorScheme.surfaceContainerHighest,
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(color: theme.colorScheme.outline),
                  ),
                  child: Row(
                    children: [
                      ClipRRect(
                        borderRadius: BorderRadius.circular(6),
                        child: SizedBox(
                          width: 48,
                          height: 48,
                          child: _selectedImageBytes != null
                              ? Image.memory(
                                  _selectedImageBytes!,
                                  fit: BoxFit.cover,
                                )
                              : Image.file(
                                  File(_selectedImagePath!),
                                  fit: BoxFit.cover,
                                  errorBuilder: (_, _, _) => Container(
                                    color: theme.colorScheme.surface,
                                    child: Icon(
                                      Icons.image_outlined,
                                      size: 20,
                                      color:
                                          theme.colorScheme.onSurfaceVariant,
                                    ),
                                  ),
                                ),
                        ),
                      ),
                      const SizedBox(width: AppSpacing.md),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              _selectedImageName ?? 'Selected image',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: theme.textTheme.titleSmall,
                            ),
                            const SizedBox(height: 2),
                            Text(
                              _selectedImagePath ?? 'Ready to upload',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: AppTheme.monoStyle.copyWith(
                                fontSize: 11,
                                color: theme.colorScheme.onSurfaceVariant,
                              ),
                            ),
                          ],
                        ),
                      ),
                      IconButton(
                        onPressed: _isSubmitting ? null : _removeImage,
                        icon: const Icon(Icons.close, size: 18),
                        tooltip: 'Remove image',
                      ),
                    ],
                  ),
                ),
              ],
              if (_errorMessage != null) ...[
                const SizedBox(height: AppSpacing.md),
                Container(
                  padding: const EdgeInsets.all(AppSpacing.md),
                  decoration: BoxDecoration(
                    color: theme.colorScheme.error.withValues(alpha: 0.08),
                    borderRadius: BorderRadius.circular(8),
                    border: Border.all(
                      color: theme.colorScheme.error.withValues(alpha: 0.28),
                    ),
                  ),
                  child: Text(
                    _errorMessage!,
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.error,
                    ),
                  ),
                ),
              ],
              const SizedBox(height: AppSpacing.lg),
              FilledButton(
                onPressed: _canSubmit ? _submit : null,
                child: _isSubmitting
                    ? SizedBox(
                        width: 18,
                        height: 18,
                        child: CircularProgressIndicator(
                          strokeWidth: 2,
                          color: theme.colorScheme.onPrimary,
                        ),
                      )
                    : Text(widget.isEditing ? 'Save changes' : 'Post'),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
