import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../auth/models/auth_models.dart';
import '../../auth/providers/auth_provider.dart';
import '../../feed/models/post_models.dart';
import '../../feed/providers/feed_provider.dart';
import '../services/social_repository.dart';

class EditProfileScreen extends StatefulWidget {
  const EditProfileScreen({super.key});
  @override
  State<EditProfileScreen> createState() => _EditProfileScreenState();
}

class _EditProfileScreenState extends State<EditProfileScreen> {
  final _form = GlobalKey<FormState>();
  final _name = TextEditingController(),
      _username = TextEditingController(),
      _bio = TextEditingController(),
      _github = TextEditingController();
  bool _busy = false;
  String? _error, _success;
  @override
  void initState() {
    super.initState();
    final user = context.read<AuthProvider>().currentUser;
    _name.text = user?.name ?? '';
    _username.text = user?.userName ?? '';
    _bio.text = user?.bio ?? '';
    _github.text = user?.gitHubLogin ?? '';
  }

  @override
  void dispose() {
    _name.dispose();
    _username.dispose();
    _bio.dispose();
    _github.dispose();
    super.dispose();
  }

  Future<void> _save(
    Future<UserProfile> Function(SocialRepository repo) action,
    String success,
  ) async {
    if (_busy) return;
    final auth = context.read<AuthProvider>();
    final userId = auth.currentUser?.id;
    final store = context.read<FeedProvider>();
    final session = store.sessionGeneration;
    setState(() {
      _busy = true;
      _error = null;
      _success = null;
    });
    try {
      final updated = await action(context.read<SocialRepository>());
      if (!mounted ||
          auth.currentUser?.id != userId ||
          session != store.sessionGeneration) {
        return;
      }
      auth.applyProfile(updated);
      store.updateAuthor(
        PostAuthor(
          id: updated.id,
          name: updated.name,
          userName: updated.userName,
          profilePictureUrl: updated.profilePictureUrl,
        ),
      );
      setState(() => _success = success);
    } catch (e) {
      if (mounted) {
        setState(
          () => _error = e is ApiException
              ? e.message
              : 'Unable to save changes. Try again.',
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _avatar() async {
    try {
      final image = await ImagePicker().pickImage(source: ImageSource.gallery);
      if (image == null || !mounted) return;
      final bytes = await image.readAsBytes();
      if (!mounted) return;
      if (bytes.length > 10 * 1024 * 1024) {
        setState(() => _error = 'Choose an image smaller than 10 MB.');
        return;
      }
      final ext = image.name.split('.').last.toLowerCase();
      if (!['jpg', 'jpeg', 'png', 'gif', 'webp'].contains(ext)) {
        setState(() => _error = 'Choose a JPG, PNG, GIF or WebP image.');
        return;
      }
      await _save(
        (repo) => repo.updateAvatar(bytes, image.name),
        'Profile picture updated.',
      );
    } catch (_) {
      if (mounted) {
        setState(() => _error = 'Unable to select an image. Try again.');
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final user = context.watch<AuthProvider>().currentUser;
    return Scaffold(
      appBar: AppBar(title: const Text('Edit profile')),
      body: Form(
        key: _form,
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (_busy) const LinearProgressIndicator(),
            if (user != null)
              Row(
                children: [
                  UserAvatar(
                    name: user.name,
                    imageUrl: user.profilePictureUrl,
                    radius: 28,
                  ),
                  const SizedBox(width: 16),
                  OutlinedButton.icon(
                    onPressed: _busy ? null : _avatar,
                    icon: const Icon(Icons.photo_outlined),
                    label: const Text('Change picture'),
                  ),
                ],
              ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _name,
              maxLength: 100,
              textCapitalization: TextCapitalization.words,
              decoration: const InputDecoration(labelText: 'Full name'),
              validator: (v) =>
                  (v?.trim().isEmpty ?? true) ? 'Enter your name.' : null,
            ),
            TextFormField(
              controller: _username,
              maxLength: 256,
              decoration: const InputDecoration(labelText: 'Username'),
              validator: (v) =>
                  (v?.trim().isEmpty ?? true) ? 'Enter a username.' : null,
            ),
            TextFormField(
              controller: _bio,
              maxLength: 1000,
              minLines: 2,
              maxLines: 5,
              decoration: const InputDecoration(labelText: 'Bio'),
            ),
            if (_error != null)
              Text(
                _error!,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            if (_success != null)
              Semantics(liveRegion: true, child: Text(_success!)),
            FilledButton(
              onPressed: _busy
                  ? null
                  : () {
                      if (_form.currentState!.validate()) {
                        _save(
                          (repo) => repo.updateProfile(
                            name: _name.text,
                            userName: _username.text,
                            bio: _bio.text,
                          ),
                          'Profile saved.',
                        );
                      }
                    },
              child: const Text('Save profile'),
            ),
            const Divider(height: 32),
            Text(
              'Public GitHub metadata',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            const SizedBox(height: 8),
            const Text(
              'Sync a public GitHub username and its public repository languages. This does not verify account ownership, connect OAuth sign-in, or change how you sign in.',
            ),
            const SizedBox(height: 12),
            TextField(
              controller: _github,
              maxLength: 39,
              decoration: const InputDecoration(
                labelText: 'Public GitHub username',
              ),
            ),
            if (user?.gitHubSyncedAt != null)
              Text(
                'Last synced ${DateFormatter.formatExact(user!.gitHubSyncedAt)}',
              ),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                OutlinedButton(
                  onPressed: _busy
                      ? null
                      : () {
                          final login = _github.text.trim();
                          if (!RegExp(
                            r'^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?$',
                          ).hasMatch(login)) {
                            setState(
                              () => _error =
                                  'Enter a valid public GitHub username.',
                            );
                            return;
                          }
                          _save(
                            (repo) => repo.syncGitHub(login),
                            'Public GitHub metadata synced. Account ownership is not verified.',
                          );
                        },
                  child: const Text('Sync public metadata'),
                ),
                if (user?.gitHubLogin != null)
                  TextButton(
                    onPressed: _busy
                        ? null
                        : () async {
                            final confirm = await showDialog<bool>(
                              context: context,
                              builder: (dialog) => AlertDialog(
                                title: const Text(
                                  'Clear public GitHub metadata',
                                ),
                                content: const Text(
                                  'Remove the public username and language metadata from your profile. Your sign-in methods stay unchanged.',
                                ),
                                actions: [
                                  TextButton(
                                    onPressed: () =>
                                        Navigator.pop(dialog, false),
                                    child: const Text('Cancel'),
                                  ),
                                  FilledButton(
                                    onPressed: () =>
                                        Navigator.pop(dialog, true),
                                    child: const Text('Clear metadata'),
                                  ),
                                ],
                              ),
                            );
                            if (confirm == true && mounted) {
                              await _save(
                                (repo) => repo.clearGitHub(),
                                'Public GitHub metadata cleared.',
                              );
                              if (mounted) _github.clear();
                            }
                          },
                    child: const Text('Clear metadata'),
                  ),
              ],
            ),
            const Divider(height: 32),
            ListTile(
              contentPadding: EdgeInsets.zero,
              title: const Text('Change password'),
              trailing: const Icon(Icons.chevron_right),
              onTap: _busy
                  ? null
                  : () => Navigator.of(context).push(
                      MaterialPageRoute<void>(
                        builder: (_) => const ChangePasswordScreen(),
                      ),
                    ),
            ),
          ],
        ),
      ),
    );
  }
}

class ChangePasswordScreen extends StatefulWidget {
  const ChangePasswordScreen({super.key});
  @override
  State<ChangePasswordScreen> createState() => _ChangePasswordScreenState();
}

class _ChangePasswordScreenState extends State<ChangePasswordScreen> {
  final _form = GlobalKey<FormState>();
  final _current = TextEditingController(),
      _password = TextEditingController(),
      _confirm = TextEditingController();
  bool _busy = false;
  String? _error;
  @override
  void dispose() {
    _current.dispose();
    _password.dispose();
    _confirm.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy || !_form.currentState!.validate()) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await context.read<SocialRepository>().changePassword(
        _current.text,
        _password.text,
        _confirm.text,
      );
      if (!mounted) return;
      _current.clear();
      _password.clear();
      _confirm.clear();
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Password changed. Refresh tokens were revoked; existing access tokens remain valid until they expire.',
          ),
        ),
      );
      Navigator.of(context).pop();
    } catch (e) {
      if (mounted) {
        setState(
          () => _error = e is ApiException
              ? e.message
              : 'Unable to change your password.',
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Change password')),
    body: Form(
      key: _form,
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const Text(
            'Enter your current password. If you only use GitHub sign-in and have no password, this action is unavailable.',
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _current,
            obscureText: true,
            autofillHints: const [AutofillHints.password],
            decoration: const InputDecoration(labelText: 'Current password'),
            validator: (v) =>
                v?.isEmpty ?? true ? 'Enter your current password.' : null,
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _password,
            obscureText: true,
            autofillHints: const [AutofillHints.newPassword],
            decoration: const InputDecoration(labelText: 'New password'),
            validator: (v) =>
                (v?.length ?? 0) < 4 ? 'Use at least 4 characters.' : null,
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _confirm,
            obscureText: true,
            decoration: const InputDecoration(
              labelText: 'Confirm new password',
            ),
            validator: (v) =>
                v != _password.text ? 'Passwords do not match.' : null,
          ),
          if (_error != null)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 16),
              child: Text(
                _error!,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            ),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: _busy ? null : _submit,
            child: Text(_busy ? 'Changing password…' : 'Change password'),
          ),
        ],
      ),
    ),
  );
}
