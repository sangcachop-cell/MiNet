import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';
import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/theme/theme_controller.dart';
import '../providers/auth_provider.dart';

enum _AuthMode { signIn, register }

class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  static final RegExp _emailRegex = RegExp(r'^[^@\s]+@[^@\s]+\.[^@\s]+$');

  final _formKey = GlobalKey<FormState>();
  final _firstNameController = TextEditingController();
  final _lastNameController = TextEditingController();
  final _emailController = TextEditingController();
  final _passwordController = TextEditingController();

  _AuthMode _mode = _AuthMode.signIn;
  bool _obscurePassword = true;
  bool _submitted = false;

  @override
  void dispose() {
    _firstNameController.dispose();
    _lastNameController.dispose();
    _emailController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  void _setMode(_AuthMode nextMode) {
    if (_mode == nextMode) return;
    context.read<AuthProvider>().clearError();
    setState(() {
      _mode = nextMode;
      _submitted = false;
    });
  }

  Future<void> _submit() async {
    setState(() {
      _submitted = true;
    });

    if (!(_formKey.currentState?.validate() ?? false)) {
      return;
    }

    FocusScope.of(context).unfocus();
    final auth = context.read<AuthProvider>();

    if (_mode == _AuthMode.signIn) {
      await auth.login(
        _emailController.text.trim(),
        _passwordController.text,
      );
    } else {
      await auth.register(
        firstName: _firstNameController.text.trim(),
        lastName: _lastNameController.text.trim(),
        email: _emailController.text.trim(),
        password: _passwordController.text,
      );
    }
  }

  Future<void> _signInWithGitHub() async {
    FocusScope.of(context).unfocus();
    final auth = context.read<AuthProvider>();
    final startUri = await auth.beginGitHubSignIn();

    try {
      final launched = await launchUrl(
        startUri,
        mode: LaunchMode.externalApplication,
      );
      if (!launched) {
        await auth.cancelPendingGitHubSignIn();
        if (mounted) {
          ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(
              content: Text('Could not open browser for GitHub sign-in.'),
            ),
          );
        }
      }
    } catch (_) {
      await auth.cancelPendingGitHubSignIn();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('Could not open browser for GitHub sign-in.'),
          ),
        );
      }
    }
  }

  Future<void> _openForgotPasswordDialog() async {
    final auth = context.read<AuthProvider>();
    final resetDone = await showDialog<bool>(
      context: context,
      builder: (_) => _ForgotPasswordDialog(
        initialEmail: _emailController.text.trim(),
        onRequestReset: auth.forgotPassword,
        onConfirmReset: ({
          required email,
          required token,
          required newPassword,
          required confirmPassword,
        }) => auth.resetPassword(
          email: email,
          token: token,
          newPassword: newPassword,
          confirmPassword: confirmPassword,
        ),
      ),
    );
    if (resetDone == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Password reset. Sign in with your new password.'),
        ),
      );
    }
  }

  Future<void> _openServerUrlDialog() async {
    final auth = context.read<AuthProvider>();
    final updated = await showDialog<bool>(
      context: context,
      builder: (_) => _ServerUrlDialog(
        initialUrl: AppConfig.baseUrl,
        onSave: auth.updateServerUrl,
      ),
    );

    if (updated == true && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Server URL set to ${AppConfig.baseUrl}'),
        ),
      );
    }
  }

  String? _validateName(String? value, String lowerLabel, String titleLabel) {
    final text = (value ?? '').trim();
    if (text.isEmpty) {
      return 'Enter your $lowerLabel.';
    }
    if (text.length > 100) {
      return '$titleLabel must be 100 characters or fewer.';
    }
    return null;
  }

  String? _validateEmail(String? value) {
    final text = (value ?? '').trim();
    if (text.isEmpty) {
      return 'Enter your email address.';
    }
    if (text.length > 256 || !_emailRegex.hasMatch(text)) {
      return 'Enter a valid email address.';
    }
    return null;
  }

  String? _validatePassword(String? value) {
    final text = value ?? '';
    if (text.isEmpty) {
      return 'Enter your password.';
    }
    if (text.length < 4) {
      return 'Password must be at least 4 characters.';
    }
    if (text.length > 256) {
      return 'Password must be 256 characters or fewer.';
    }
    return null;
  }

  @override
  Widget build(BuildContext context) {
    final auth = context.watch<AuthProvider>();
    final themeController = ThemeModeController.maybeOf(context, listen: true);
    final theme = Theme.of(context);
    final scheme = theme.colorScheme;
    final textTheme = theme.textTheme;
    final isRegister = _mode == _AuthMode.register;

    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsets.only(
                top: AppSpacing.sm,
                right: AppSpacing.sm,
                left: AppSpacing.sm,
              ),
              child: Row(
                mainAxisAlignment: MainAxisAlignment.end,
                children: [
                  if (themeController != null)
                    IconButton(
                      onPressed: themeController.cycle,
                      tooltip: 'Theme: ${themeController.label}',
                      icon: Icon(themeController.icon, size: 20),
                    ),
                  IconButton(
                    onPressed: auth.isBusy ? null : _openServerUrlDialog,
                    tooltip: 'Server settings',
                    icon: const Icon(Icons.dns_outlined, size: 20),
                  ),
                ],
              ),
            ),
            Expanded(
              child: Center(
                child: SingleChildScrollView(
                  padding: const EdgeInsets.fromLTRB(
                    AppSpacing.lg,
                    AppSpacing.sm,
                    AppSpacing.lg,
                    AppSpacing.xxl,
                  ),
                  child: ConstrainedBox(
                    constraints: const BoxConstraints(maxWidth: 420),
                    child: Card(
                      child: Padding(
                        padding: const EdgeInsets.all(AppSpacing.xxl),
                        child: AutofillGroup(
                          child: Form(
                            key: _formKey,
                            autovalidateMode: _submitted
                                ? AutovalidateMode.onUserInteraction
                                : AutovalidateMode.disabled,
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              crossAxisAlignment: CrossAxisAlignment.stretch,
                              children: [
                                _BrandHeader(
                                  scheme: scheme,
                                  textTheme: textTheme,
                                ),
                                const SizedBox(height: AppSpacing.xl),
                                SegmentedButton<_AuthMode>(
                                  showSelectedIcon: false,
                                  style: ButtonStyle(
                                    visualDensity: VisualDensity.comfortable,
                                    side: WidgetStatePropertyAll(
                                      BorderSide(color: scheme.outline),
                                    ),
                                    shape: WidgetStatePropertyAll(
                                      RoundedRectangleBorder(
                                        borderRadius: BorderRadius.circular(10),
                                      ),
                                    ),
                                    backgroundColor:
                                        WidgetStateProperty.resolveWith(
                                      (states) {
                                        if (states
                                            .contains(WidgetState.selected)) {
                                          return scheme.primary
                                              .withValues(alpha: 0.12);
                                        }
                                        return Colors.transparent;
                                      },
                                    ),
                                    foregroundColor:
                                        WidgetStateProperty.resolveWith(
                                      (states) {
                                        if (states
                                            .contains(WidgetState.selected)) {
                                          return scheme.primary;
                                        }
                                        return scheme.onSurfaceVariant;
                                      },
                                    ),
                                  ),
                                  segments: const [
                                    ButtonSegment<_AuthMode>(
                                      value: _AuthMode.signIn,
                                      label: Text('Sign in'),
                                    ),
                                    ButtonSegment<_AuthMode>(
                                      value: _AuthMode.register,
                                      label: Text('Create account'),
                                    ),
                                  ],
                                  selected: {_mode},
                                  onSelectionChanged: auth.isBusy
                                      ? null
                                      : (selection) => _setMode(selection.first),
                                ),
                                if (auth.errorMessage != null &&
                                    auth.errorMessage!.isNotEmpty) ...[
                                  const SizedBox(height: AppSpacing.lg),
                                  _ErrorBanner(
                                    message: auth.errorMessage!,
                                    onDismiss: auth.clearError,
                                  ),
                                ],
                                const SizedBox(height: AppSpacing.lg),
                                if (isRegister) ...[
                                  Row(
                                    crossAxisAlignment:
                                        CrossAxisAlignment.start,
                                    children: [
                                      Expanded(
                                        child: TextFormField(
                                          controller: _firstNameController,
                                          enabled: !auth.isBusy,
                                          textInputAction: TextInputAction.next,
                                          textCapitalization:
                                              TextCapitalization.words,
                                          autofillHints: const [
                                            AutofillHints.givenName,
                                          ],
                                          decoration: const InputDecoration(
                                            labelText: 'First name',
                                          ),
                                          validator: (v) => _validateName(
                                            v,
                                            'first name',
                                            'First name',
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: AppSpacing.md),
                                      Expanded(
                                        child: TextFormField(
                                          controller: _lastNameController,
                                          enabled: !auth.isBusy,
                                          textInputAction: TextInputAction.next,
                                          textCapitalization:
                                              TextCapitalization.words,
                                          autofillHints: const [
                                            AutofillHints.familyName,
                                          ],
                                          decoration: const InputDecoration(
                                            labelText: 'Last name',
                                          ),
                                          validator: (v) => _validateName(
                                            v,
                                            'last name',
                                            'Last name',
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: AppSpacing.md),
                                ],
                                TextFormField(
                                  controller: _emailController,
                                  enabled: !auth.isBusy,
                                  keyboardType: TextInputType.emailAddress,
                                  autocorrect: false,
                                  enableSuggestions: false,
                                  textInputAction: TextInputAction.next,
                                  autofillHints: const [AutofillHints.email],
                                  decoration: const InputDecoration(
                                    labelText: 'Email',
                                    hintText: 'dev@example.com',
                                    prefixIcon: Icon(
                                      Icons.mail_outlined,
                                      size: 18,
                                    ),
                                  ),
                                  validator: _validateEmail,
                                ),
                                const SizedBox(height: AppSpacing.md),
                                TextFormField(
                                  controller: _passwordController,
                                  enabled: !auth.isBusy,
                                  obscureText: _obscurePassword,
                                  autocorrect: false,
                                  enableSuggestions: false,
                                  textInputAction: TextInputAction.done,
                                  autofillHints: isRegister
                                      ? const [AutofillHints.newPassword]
                                      : const [AutofillHints.password],
                                  onFieldSubmitted: (_) => _submit(),
                                  decoration: InputDecoration(
                                    labelText: 'Password',
                                    helperText: isRegister
                                        ? 'At least 4 chars in local dev; 12+ chars with upper, lower, digit, and symbol in production.'
                                        : null,
                                    helperMaxLines: 2,
                                    prefixIcon: const Icon(
                                      Icons.lock_outlined,
                                      size: 18,
                                    ),
                                    suffixIcon: IconButton(
                                      onPressed: () {
                                        setState(() {
                                          _obscurePassword = !_obscurePassword;
                                        });
                                      },
                                      tooltip: _obscurePassword
                                          ? 'Show password'
                                          : 'Hide password',
                                      icon: Icon(
                                        _obscurePassword
                                            ? Icons.visibility_outlined
                                            : Icons.visibility_off_outlined,
                                        size: 18,
                                      ),
                                    ),
                                  ),
                                  validator: _validatePassword,
                                ),
                                if (!isRegister)
                                  Align(
                                    alignment: Alignment.centerRight,
                                    child: TextButton(
                                      onPressed: auth.isBusy
                                          ? null
                                          : _openForgotPasswordDialog,
                                      child: const Text('Forgot password?'),
                                    ),
                                  ),
                                SizedBox(
                                  height: isRegister
                                      ? AppSpacing.xl
                                      : AppSpacing.sm,
                                ),
                                FilledButton(
                                  onPressed: auth.isBusy ? null : _submit,
                                  child: auth.isBusy
                                      ? Row(
                                          mainAxisAlignment:
                                              MainAxisAlignment.center,
                                          mainAxisSize: MainAxisSize.min,
                                          children: [
                                            SizedBox(
                                              width: 16,
                                              height: 16,
                                              child: CircularProgressIndicator(
                                                strokeWidth: 2,
                                                color: scheme.onPrimary,
                                              ),
                                            ),
                                            const SizedBox(
                                              width: AppSpacing.sm,
                                            ),
                                            Text(
                                              isRegister
                                                  ? 'Creating account'
                                                  : 'Signing in',
                                            ),
                                          ],
                                        )
                                      : Text(
                                          isRegister
                                              ? 'Create account'
                                              : 'Sign in',
                                        ),
                                ),
                                const SizedBox(height: AppSpacing.lg),
                                Row(
                                  children: [
                                    const Expanded(child: Divider()),
                                    Padding(
                                      padding: const EdgeInsets.symmetric(
                                        horizontal: AppSpacing.md,
                                      ),
                                      child: Text(
                                        'or',
                                        style: textTheme.bodySmall,
                                      ),
                                    ),
                                    const Expanded(child: Divider()),
                                  ],
                                ),
                                const SizedBox(height: AppSpacing.lg),
                                OutlinedButton.icon(
                                  onPressed:
                                      auth.isBusy ? null : _signInWithGitHub,
                                  icon:
                                      const Icon(Icons.code_outlined, size: 18),
                                  label: const Text('Continue with GitHub'),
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
            ),
          ],
        ),
      ),
    );
  }
}

class _BrandHeader extends StatelessWidget {
  final ColorScheme scheme;
  final TextTheme textTheme;

  const _BrandHeader({
    required this.scheme,
    required this.textTheme,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Container(
          width: 40,
          height: 40,
          decoration: BoxDecoration(
            color: scheme.primary.withValues(alpha: 0.10),
            borderRadius: BorderRadius.circular(10),
            border: Border.all(
              color: scheme.primary.withValues(alpha: 0.24),
              width: 1,
            ),
          ),
          alignment: Alignment.center,
          child: Icon(
            Icons.terminal_outlined,
            size: 20,
            color: scheme.primary,
          ),
        ),
        const SizedBox(width: AppSpacing.md),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'MiNet',
                style: textTheme.titleLarge?.copyWith(
                  fontSize: 22,
                  fontWeight: FontWeight.w600,
                  letterSpacing: -0.4,
                ),
              ),
              const SizedBox(height: AppSpacing.xs),
              Text(
                'Developer network and GitHub feed',
                style: textTheme.bodySmall,
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _ErrorBanner extends StatelessWidget {
  final String message;
  final VoidCallback onDismiss;

  const _ErrorBanner({
    required this.message,
    required this.onDismiss,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final errorColor = theme.colorScheme.error;

    return Container(
      padding: const EdgeInsets.symmetric(
        horizontal: AppSpacing.md,
        vertical: AppSpacing.sm,
      ),
      decoration: BoxDecoration(
        color: errorColor.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(10),
        border: Border.all(
          color: errorColor.withValues(alpha: 0.28),
          width: 1,
        ),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.center,
        children: [
          Icon(
            Icons.error_outline,
            size: 16,
            color: errorColor,
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Text(
              message,
              style: theme.textTheme.bodySmall?.copyWith(
                color: errorColor,
                height: 1.4,
              ),
            ),
          ),
          const SizedBox(width: AppSpacing.xs),
          InkWell(
            onTap: onDismiss,
            borderRadius: BorderRadius.circular(8),
            child: Padding(
              padding: const EdgeInsets.all(AppSpacing.xs),
              child: Icon(
                Icons.close_outlined,
                size: 16,
                color: errorColor,
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _ServerUrlDialog extends StatefulWidget {
  final String initialUrl;
  final Future<void> Function(String url) onSave;

  const _ServerUrlDialog({
    required this.initialUrl,
    required this.onSave,
  });

  @override
  State<_ServerUrlDialog> createState() => _ServerUrlDialogState();
}

class _ServerUrlDialogState extends State<_ServerUrlDialog> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _controller;
  bool _saving = false;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _controller = TextEditingController(text: widget.initialUrl);
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (!(_formKey.currentState?.validate() ?? false)) return;

    setState(() {
      _saving = true;
      _errorText = null;
    });

    try {
      await widget.onSave(_controller.text);
      if (mounted) {
        Navigator.of(context).pop(true);
      }
    } on FormatException catch (e) {
      if (mounted) {
        setState(() {
          _saving = false;
          _errorText = e.message;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _saving = false;
          _errorText = 'Could not save server URL.';
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return AlertDialog(
      title: const Text('Server URL'),
      content: SizedBox(
        width: 360,
        child: Form(
          key: _formKey,
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Configure the MiNet backend address used for API requests and SignalR hubs.',
                style: theme.textTheme.bodySmall,
              ),
              const SizedBox(height: AppSpacing.md),
              TextFormField(
                controller: _controller,
                enabled: !_saving,
                style: theme.textTheme.bodyMedium?.merge(AppTheme.monoStyle),
                keyboardType: TextInputType.url,
                autocorrect: false,
                enableSuggestions: false,
                textInputAction: TextInputAction.done,
                onFieldSubmitted: (_) => _save(),
                decoration: InputDecoration(
                  labelText: 'Backend URL',
                  hintText: 'http://10.0.2.2:5223',
                  errorText: _errorText,
                ),
                validator: AuthProvider.validateServerUrl,
              ),
            ],
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _saving ? null : () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: _saving ? null : _save,
          child: const Text('Save'),
        ),
      ],
    );
  }
}

class _ForgotPasswordDialog extends StatefulWidget {
  final String initialEmail;
  final Future<String> Function(String email) onRequestReset;
  final Future<void> Function({
    required String email,
    required String token,
    required String newPassword,
    required String confirmPassword,
  }) onConfirmReset;

  const _ForgotPasswordDialog({
    required this.initialEmail,
    required this.onRequestReset,
    required this.onConfirmReset,
  });

  @override
  State<_ForgotPasswordDialog> createState() => _ForgotPasswordDialogState();
}

class _ForgotPasswordDialogState extends State<_ForgotPasswordDialog> {
  late final TextEditingController _emailController;
  final _tokenController = TextEditingController();
  final _passwordController = TextEditingController();
  final _confirmController = TextEditingController();
  bool _hasToken = false;
  bool _submitting = false;
  String? _info;
  String? _error;

  @override
  void initState() {
    super.initState();
    _emailController = TextEditingController(text: widget.initialEmail);
  }

  @override
  void dispose() {
    _emailController.dispose();
    _tokenController.dispose();
    _passwordController.dispose();
    _confirmController.dispose();
    super.dispose();
  }

  Future<void> _sendResetRequest() async {
    final email = _emailController.text.trim();
    if (email.isEmpty || !email.contains('@')) {
      setState(() => _error = 'Enter a valid email address.');
      return;
    }
    setState(() {
      _submitting = true;
      _error = null;
      _info = null;
    });
    try {
      final msg = await widget.onRequestReset(email);
      if (!mounted) return;
      setState(() {
        _info = msg;
        _hasToken = true;
      });
    } catch (e) {
      if (!mounted) return;
      setState(
        () => _error = e is ApiException
            ? e.message
            : 'Unable to request password reset right now.',
      );
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  Future<void> _submitReset() async {
    final email = _emailController.text.trim();
    final token = _tokenController.text.trim();
    final newPassword = _passwordController.text;
    final confirmPassword = _confirmController.text;
    if (email.isEmpty || token.isEmpty || newPassword.isEmpty) {
      setState(() => _error = 'Fill in email, reset token, and new password.');
      return;
    }
    if (newPassword != confirmPassword) {
      setState(() => _error = 'Passwords do not match.');
      return;
    }
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      await widget.onConfirmReset(
        email: email,
        token: token,
        newPassword: newPassword,
        confirmPassword: confirmPassword,
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (e) {
      if (!mounted) return;
      setState(
        () => _error = e is ApiException
            ? e.message
            : 'Unable to reset password right now.',
      );
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return AlertDialog(
      title: Text(_hasToken ? 'Reset password' : 'Forgot password'),
      content: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 400),
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                _hasToken
                    ? 'Enter the reset token from your email and choose a new password.'
                    : 'Enter your account email to receive password reset instructions.',
                style: theme.textTheme.bodySmall,
              ),
              const SizedBox(height: AppSpacing.md),
              TextField(
                controller: _emailController,
                enabled: !_submitting,
                keyboardType: TextInputType.emailAddress,
                decoration: const InputDecoration(labelText: 'Email'),
              ),
              if (_hasToken) ...[
                const SizedBox(height: AppSpacing.sm),
                TextField(
                  controller: _tokenController,
                  enabled: !_submitting,
                  decoration: const InputDecoration(labelText: 'Reset token'),
                ),
                const SizedBox(height: AppSpacing.sm),
                TextField(
                  controller: _passwordController,
                  enabled: !_submitting,
                  obscureText: true,
                  decoration: const InputDecoration(labelText: 'New password'),
                ),
                const SizedBox(height: AppSpacing.sm),
                TextField(
                  controller: _confirmController,
                  enabled: !_submitting,
                  obscureText: true,
                  decoration: const InputDecoration(
                    labelText: 'Confirm new password',
                  ),
                ),
              ],
              if (_info != null) ...[
                const SizedBox(height: AppSpacing.sm),
                Text(_info!, style: theme.textTheme.bodySmall),
              ],
              if (_error != null) ...[
                const SizedBox(height: AppSpacing.sm),
                Text(
                  _error!,
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.error,
                  ),
                ),
              ],
              if (!_hasToken)
                Align(
                  alignment: Alignment.centerLeft,
                  child: TextButton(
                    onPressed: _submitting
                        ? null
                        : () => setState(() {
                              _hasToken = true;
                              _error = null;
                            }),
                    child: const Text('Already have a reset token?'),
                  ),
                ),
            ],
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: _submitting
              ? null
              : (_hasToken ? _submitReset : _sendResetRequest),
          child: Text(_hasToken ? 'Reset password' : 'Send instructions'),
        ),
      ],
    );
  }
}
