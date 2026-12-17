import 'dart:async';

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
import '../models/parity_models.dart';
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
  bool _loadingSecurity = false;
  LoginMethodsInfo? _loginMethods;
  String? _error, _success;
  @override
  void initState() {
    super.initState();
    final user = context.read<AuthProvider>().currentUser;
    _name.text = user?.name ?? '';
    _username.text = user?.userName ?? '';
    _bio.text = user?.bio ?? '';
    _github.text = user?.gitHubLogin ?? '';
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) unawaited(_loadLoginMethods());
    });
  }

  Future<void> _loadLoginMethods() async {
    if (!mounted) return;
    setState(() => _loadingSecurity = true);
    try {
      final info = await context.read<SocialRepository>().getLoginMethods();
      if (mounted) setState(() => _loginMethods = info);
    } catch (_) {
      // Security metadata is optional; errors are handled when invoking actions.
    } finally {
      if (mounted) setState(() => _loadingSecurity = false);
    }
  }

  void _showSnack(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));
  }

  Future<void> _resendEmailConfirmation(String email) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      final msg = await context.read<AuthProvider>().requestEmailConfirmation(
        email,
      );
      _showSnack(msg);
    } catch (e) {
      _showSnack(
        e is ApiException ? e.message : 'Unable to send confirmation email.',
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _openConfirmEmailDialog(int userId) async {
    final tokenController = TextEditingController();
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Confirm email'),
        content: TextField(
          controller: tokenController,
          decoration: const InputDecoration(
            labelText: 'Confirmation token',
            hintText: 'Paste token from your email',
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: const Text('Confirm'),
          ),
        ],
      ),
    );
    final token = tokenController.text.trim();
    tokenController.dispose();
    if (confirmed != true || token.isEmpty || !mounted) return;
    setState(() => _busy = true);
    try {
      await context.read<AuthProvider>().confirmEmail(
        userId: userId,
        token: token,
      );
      _showSnack('Email confirmed.');
      await _loadLoginMethods();
    } catch (e) {
      _showSnack(
        e is ApiException ? e.message : 'Unable to confirm email.',
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _openSetPasswordDialog() async {
    final tokenController = TextEditingController();
    final passController = TextEditingController();
    final confirmController = TextEditingController();
    String? dialogError;
    String? dialogInfo;
    var submitting = false;

    await showDialog<void>(
      context: context,
      builder: (dialogContext) => StatefulBuilder(
        builder: (context, setDialogState) => AlertDialog(
          title: const Text('Set a password'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const Text(
                  'Request a verification token first, then enter the token and your new password.',
                ),
                const SizedBox(height: 8),
                OutlinedButton(
                  onPressed: submitting
                      ? null
                      : () async {
                          final repo = this.context.read<SocialRepository>();
                          setDialogState(() {
                            submitting = true;
                            dialogError = null;
                          });
                          try {
                            final msg = await repo.requestSetPassword();
                            if (dialogContext.mounted) {
                              setDialogState(() => dialogInfo = msg);
                            }
                          } catch (e) {
                            if (dialogContext.mounted) {
                              setDialogState(
                                () => dialogError = e is ApiException
                                    ? e.message
                                    : 'Unable to send verification token.',
                              );
                            }
                          } finally {
                            if (dialogContext.mounted) {
                              setDialogState(() => submitting = false);
                            }
                          }
                        },
                  child: const Text('Send verification token'),
                ),
                if (dialogInfo != null) ...[
                  const SizedBox(height: 8),
                  Text(dialogInfo!),
                ],
                const SizedBox(height: 8),
                TextField(
                  controller: tokenController,
                  decoration: const InputDecoration(
                    labelText: 'Verification token',
                  ),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: passController,
                  obscureText: true,
                  decoration: const InputDecoration(labelText: 'New password'),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: confirmController,
                  obscureText: true,
                  decoration: const InputDecoration(
                    labelText: 'Confirm new password',
                  ),
                ),
                if (dialogError != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    dialogError!,
                    style: TextStyle(
                      color: Theme.of(context).colorScheme.error,
                    ),
                  ),
                ],
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: submitting
                  ? null
                  : () => Navigator.pop(dialogContext),
              child: const Text('Cancel'),
            ),
            FilledButton(
              onPressed: submitting
                  ? null
                  : () async {
                      if (passController.text != confirmController.text) {
                        setDialogState(
                          () => dialogError = 'Passwords do not match.',
                        );
                        return;
                      }
                      final repo = this.context.read<SocialRepository>();
                      setDialogState(() {
                        submitting = true;
                        dialogError = null;
                      });
                      try {
                        await repo.setPassword(
                          token: tokenController.text,
                          newPassword: passController.text,
                          confirmPassword: confirmController.text,
                        );
                        if (dialogContext.mounted) {
                          Navigator.pop(dialogContext);
                        }
                        if (mounted) {
                          _showSnack('Password set successfully.');
                          await _loadLoginMethods();
                        }
                      } catch (e) {
                        if (dialogContext.mounted) {
                          setDialogState(
                            () => dialogError = e is ApiException
                                ? e.message
                                : 'Unable to set password.',
                          );
                        }
                      } finally {
                        if (dialogContext.mounted) {
                          setDialogState(() => submitting = false);
                        }
                      }
                    },
              child: const Text('Save password'),
            ),
          ],
        ),
      ),
    );
    tokenController.dispose();
    passController.dispose();
    confirmController.dispose();
  }

  Future<void> _unlinkGitHub() async {
    final passwordController = TextEditingController();
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Unlink GitHub sign-in'),
        content: TextField(
          controller: passwordController,
          obscureText: true,
          decoration: const InputDecoration(
            labelText: 'Current password',
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: const Text('Unlink'),
          ),
        ],
      ),
    );
    final password = passwordController.text;
    passwordController.dispose();
    if (confirmed != true || !mounted) return;
    setState(() => _busy = true);
    try {
      await context.read<SocialRepository>().unlinkGitHubLogin(
        currentPassword: password,
      );
      _showSnack('GitHub sign-in unlinked.');
      await _loadLoginMethods();
    } catch (e) {
      _showSnack(
        e is ApiException ? e.message : 'Unable to unlink GitHub sign-in.',
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirmLogoutAll() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Sign out all devices'),
        content: const Text(
          'This will revoke all active sessions on every device, including this one.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: const Text('Sign out all'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;
    setState(() => _busy = true);
    try {
      await context.read<AuthProvider>().logoutAll();
      if (mounted) Navigator.of(context).popUntil((route) => route.isFirst);
    } catch (e) {
      _showSnack(
        e is ApiException ? e.message : 'Unable to sign out all devices.',
      );
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _confirmDeleteAccount() async {
    final hasPassword = _loginMethods?.hasPassword ?? true;
    if (!hasPassword) {
      await showDialog<void>(
        context: context,
        builder: (dialogContext) => AlertDialog(
          title: const Text('Set a password first'),
          content: const Text(
            'Your account currently uses external sign-in without a local password. Set an account password first to confirm permanent account deletion.',
          ),
          actions: [
            FilledButton(
              onPressed: () => Navigator.pop(dialogContext),
              child: const Text('OK'),
            ),
          ],
        ),
      );
      return;
    }
    final passwordController = TextEditingController();
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Delete account'),
        content: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const Text(
              'This permanently deletes your MiNet account, posts, and profile data. This cannot be undone.',
            ),
            if (hasPassword) ...[
              const SizedBox(height: 12),
              TextField(
                controller: passwordController,
                obscureText: true,
                decoration: const InputDecoration(
                  labelText: 'Confirm with current password',
                ),
              ),
            ],
          ],
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            style: FilledButton.styleFrom(
              backgroundColor: Theme.of(dialogContext).colorScheme.error,
              foregroundColor: Theme.of(dialogContext).colorScheme.onError,
            ),
            onPressed: () => Navigator.pop(dialogContext, true),
            child: const Text('Delete account'),
          ),
        ],
      ),
    );
    final password = passwordController.text;
    passwordController.dispose();
    if (confirmed != true || !mounted) return;
    setState(() => _busy = true);
    try {
      await context.read<SocialRepository>().deleteAccount(
        currentPassword: hasPassword ? password : null,
      );
      if (!mounted) return;
      await context.read<AuthProvider>().completeAccountDeleted();
      if (mounted) Navigator.of(context).popUntil((route) => route.isFirst);
    } catch (e) {
      _showSnack(
        e is ApiException ? e.message : 'Unable to delete account.',
      );
      if (mounted) setState(() => _busy = false);
    }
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
            Text(
              'Account security',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (_loadingSecurity)
              const Padding(
                padding: EdgeInsets.only(top: 8),
                child: LinearProgressIndicator(),
              ),
            const SizedBox(height: 8),
            if (_loginMethods != null) ...[
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: Icon(
                  _loginMethods!.emailConfirmed
                      ? Icons.verified_outlined
                      : Icons.mark_email_unread_outlined,
                ),
                title: const Text('Email verification'),
                subtitle: Text(
                  _loginMethods!.emailConfirmed
                      ? 'Verified (${user?.email ?? ''})'
                      : 'Not verified',
                ),
                trailing: _loginMethods!.emailConfirmed ||
                        (user?.email?.isEmpty ?? true)
                    ? null
                    : Wrap(
                        spacing: 4,
                        children: [
                          TextButton(
                            onPressed: _busy
                                ? null
                                : () => _resendEmailConfirmation(user!.email!),
                            child: const Text('Resend'),
                          ),
                          TextButton(
                            onPressed: _busy
                                ? null
                                : () => _openConfirmEmailDialog(user!.id),
                            child: const Text('Confirm'),
                          ),
                        ],
                      ),
              ),
              if (!_loginMethods!.hasPassword)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: const Icon(Icons.password_outlined),
                  title: const Text('Set a password'),
                  subtitle: const Text(
                    'Add a local password in addition to external sign-in.',
                  ),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: _busy ? null : _openSetPasswordDialog,
                ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.link_outlined),
                title: const Text('Linked sign-in methods'),
                subtitle: Text(
                  _loginMethods!.externalProviders.isEmpty
                      ? 'Email and password only'
                      : _loginMethods!.externalProviders
                            .map((p) => p.displayName)
                            .join(', '),
                ),
                trailing: _loginMethods!.hasGitHubLinked &&
                        _loginMethods!.canUnlinkGitHub
                    ? TextButton(
                        onPressed: _busy ? null : _unlinkGitHub,
                        child: const Text('Unlink GitHub'),
                      )
                    : null,
              ),
            ],
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.lock_outline),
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
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.devices_other_outlined),
              title: const Text('Sign out all devices'),
              subtitle: const Text('Revoke every active session immediately.'),
              onTap: _busy ? null : _confirmLogoutAll,
            ),
            const SizedBox(height: 8),
            OutlinedButton.icon(
              onPressed: _busy ? null : _confirmDeleteAccount,
              style: OutlinedButton.styleFrom(
                foregroundColor: Theme.of(context).colorScheme.error,
                side: BorderSide(
                  color: Theme.of(
                    context,
                  ).colorScheme.error.withValues(alpha: 0.45),
                ),
              ),
              icon: const Icon(Icons.delete_forever_outlined, size: 18),
              label: const Text('Delete account'),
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
