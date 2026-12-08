import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../providers/stories_provider.dart';

class CreateStorySheet extends StatefulWidget {
  final StoriesProvider provider;
  final Future<XFile?> Function()? pickImage;

  const CreateStorySheet({super.key, required this.provider, this.pickImage});

  static Future<bool?> show(BuildContext context, StoriesProvider provider) =>
      showModalBottomSheet<bool>(
        context: context,
        isScrollControlled: true,
        useSafeArea: true,
        builder: (_) => CreateStorySheet(provider: provider),
      );

  @override
  State<CreateStorySheet> createState() => _CreateStorySheetState();
}

class _CreateStorySheetState extends State<CreateStorySheet> {
  late final int _generation = widget.provider.sessionGeneration;
  Uint8List? _bytes;
  String? _fileName;
  String? _error;
  bool _picking = false;
  bool _submitting = false;

  bool get _current =>
      mounted &&
      widget.provider.hasSession &&
      widget.provider.sessionGeneration == _generation;

  Future<void> _pick() async {
    if (_picking || _submitting || !_current) return;
    setState(() {
      _picking = true;
      _error = null;
    });
    try {
      final picked =
          await (widget.pickImage?.call() ??
              ImagePicker().pickImage(source: ImageSource.gallery));
      if (picked == null || !_current) return;
      final name = picked.name;
      if (!RegExp(
        r'\.(jpe?g|png|gif|webp)$',
        caseSensitive: false,
      ).hasMatch(name)) {
        throw const ApiException(
          title: 'Invalid image',
          message: 'Only JPG, PNG, GIF, or WEBP images are supported.',
        );
      }
      final length = await picked.length();
      if (!_current) return;
      if (length == 0 || length > AppConfig.maxUploadBytes) {
        throw const ApiException(
          title: 'Invalid image',
          message: 'Select an image up to 10 MB.',
        );
      }
      final bytes = await picked.readAsBytes();
      if (!_current) return;
      if (bytes.isEmpty || bytes.length > AppConfig.maxUploadBytes) {
        throw const ApiException(
          title: 'Invalid image',
          message: 'Select an image up to 10 MB.',
        );
      }
      setState(() {
        _bytes = bytes;
        _fileName = name;
      });
    } catch (error) {
      if (_current) {
        setState(() {
          _error = error is ApiException
              ? error.message
              : 'Unable to pick an image. Please try again.';
        });
      }
    } finally {
      if (mounted) {
        setState(() {
          _picking = false;
        });
      }
    }
  }

  Future<void> _submit() async {
    if (!_current || _submitting || _bytes == null || _fileName == null) return;
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final created = await widget.provider.create(
        bytes: _bytes!,
        fileName: _fileName!,
      );
      if (created && mounted && _current) {
        Navigator.of(context).pop(true);
      }
    } catch (error) {
      if (mounted && _current) {
        setState(() {
          _error = error is ApiException
              ? error.message
              : 'Unable to publish story. Please try again.';
        });
      }
    } finally {
      if (mounted) {
        setState(() {
          _submitting = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: widget.provider,
    builder: (context, _) {
      final active = _current;
      return Padding(
        padding: EdgeInsets.fromLTRB(
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.lg,
          AppSpacing.lg + MediaQuery.viewInsetsOf(context).bottom,
        ),
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text('New story', style: Theme.of(context).textTheme.titleLarge),
              const SizedBox(height: AppSpacing.sm),
              const Text(
                'Share an image for 24 hours. JPG, PNG, GIF, or WEBP, up to 10 MB.',
              ),
              if (!active)
                const Padding(
                  padding: EdgeInsets.only(top: AppSpacing.md),
                  child: Text(
                    'Your session changed. Reopen Stories to continue.',
                  ),
                ),
              if (_bytes != null && active)
                Padding(
                  padding: const EdgeInsets.only(top: AppSpacing.md),
                  child: SizedBox(
                    height: 220,
                    child: Image.memory(
                      _bytes!,
                      fit: BoxFit.contain,
                      errorBuilder: (_, _, _) => const Center(
                        child: Text('Image preview unavailable.'),
                      ),
                    ),
                  ),
                ),
              if (_error != null)
                Padding(
                  padding: const EdgeInsets.only(top: AppSpacing.md),
                  child: Text(
                    _error!,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ),
              const SizedBox(height: AppSpacing.md),
              OutlinedButton.icon(
                onPressed: active && !_picking && !_submitting ? _pick : null,
                icon: const Icon(Icons.photo_outlined),
                label: Text(
                  _picking
                      ? 'Opening gallery...'
                      : _bytes == null
                      ? 'Choose image'
                      : 'Change image',
                ),
              ),
              const SizedBox(height: AppSpacing.sm),
              FilledButton(
                onPressed: active && !_picking && !_submitting && _bytes != null
                    ? _submit
                    : null,
                child: Text(_submitting ? 'Publishing...' : 'Publish story'),
              ),
            ],
          ),
        ),
      );
    },
  );
}
