function openPostDeleteConfirmation(postId) {
    if (window.UIkit) {
        var openDropdown = document.querySelector('.post-options-dropdown.uk-open');
        if (openDropdown) UIkit.dropdown(openDropdown).hide();
    }

    var postIdInput = document.getElementById('deleteConfirmationPostId');
    if (postIdInput) postIdInput.value = postId;

    if (window.UIkit) UIkit.modal('#postDeleteDialog').show();
}

function showPostActionError(message) {
    var existing = document.getElementById('minet-ajax-error');
    if (!existing) {
        existing = document.createElement('div');
        existing.id = 'minet-ajax-error';
        existing.setAttribute('role', 'alert');
        existing.className = 'fixed bottom-4 right-4 z-50 max-w-sm rounded-lg bg-red-600 text-white text-sm px-4 py-2.5 shadow-lg';
        document.body.appendChild(existing);
    }
    existing.textContent = message;
    clearTimeout(existing._hideTimer);
    existing._hideTimer = setTimeout(function () {
        if (existing.parentNode) existing.parentNode.removeChild(existing);
    }, 4500);
}

function submitPostActionForm(form) {
    var postIdInput = form.querySelector('input[name="postId"]');
    if (!postIdInput) return;

    var postId = postIdInput.value;
    var postContainer = document.getElementById('post-' + postId);
    if (!postContainer) return;

    var submitBtn = form.querySelector('button[type="submit"], button');
    if (submitBtn) submitBtn.disabled = true;

    fetch(form.action, {
        method: 'POST',
        body: new FormData(form)
    })
        .then(function (response) {
            if (!response.ok || response.redirected) {
                throw new Error('HTTP ' + response.status);
            }
            var contentType = response.headers.get('content-type') || '';
            if (contentType.toLowerCase().indexOf('text/html') === -1) {
                throw new Error('Unexpected content-type: ' + contentType);
            }
            return response.text();
        })
        .then(function (html) {
            if (!html || html.indexOf('id="post-' + postId + '"') === -1) {
                throw new Error('Unexpected response payload');
            }
            postContainer.outerHTML = html;
            if (window.UIkit) {
                var refreshed = document.getElementById('post-' + postId);
                UIkit.update(refreshed || document.body);
            }
        })
        .catch(function (error) {
            if (submitBtn) submitBtn.disabled = false;
            console.error('Post action failed:', error);
            showPostActionError('Unable to complete this action. Please refresh and try again.');
        });
}

document.addEventListener('click', function (event) {
    var trigger = event.target.closest('.post-options-trigger');
    if (trigger && window.UIkit) {
        var dropdownEl = trigger.nextElementSibling;
        if (dropdownEl && dropdownEl.classList.contains('post-options-dropdown') && !UIkit.getComponent(dropdownEl, 'dropdown')) {
            event.preventDefault();
            UIkit.dropdown(dropdownEl).toggle();
            return;
        }
    }

    var button = event.target.closest('.like-button, .favorite-button');
    if (!button) return;

    var form = button.closest('form');
    if (form && form.querySelector('input[name="postId"]')) {
        event.preventDefault();
        submitPostActionForm(form);
    }
});

document.addEventListener('submit', function (event) {
    var form = event.target;
    if (!form || !form.classList) return;

    if (form.classList.contains('add-comment-form') || form.classList.contains('remove-comment-form')) {
        event.preventDefault();
        submitPostActionForm(form);
    }
});

// Delegation keeps copy controls working after a post is replaced by AJAX.
document.addEventListener('click', async function (event) {
    var button = event.target.closest('.copy-code-button');
    if (!button) return;
    var block = button.closest('.post-code-block');
    var code = block && block.querySelector('code');
    var status = block && block.querySelector('.copy-code-status');
    if (!code) return;
    button.disabled = true;
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(code.textContent);
        } else {
            var input = document.createElement('textarea');
            input.value = code.textContent;
            input.style.position = 'fixed';
            input.style.opacity = '0';
            document.body.appendChild(input);
            try {
                input.select();
                if (!document.execCommand('copy')) throw new Error('Clipboard unavailable');
            } finally { input.remove(); button.focus(); }
        }
        if (status) status.textContent = 'Copied';
    } catch (_) {
        if (status) status.textContent = 'Copy failed. Select the code and copy it manually.';
    } finally { button.disabled = false; }
});

document.addEventListener('DOMContentLoaded', function () {
    var current = new URL(window.location.href);
    document.querySelectorAll('[data-web-nav] a').forEach(function (link) {
        var target = new URL(link.href, window.location.origin);
        var active = target.pathname.toLowerCase() === current.pathname.toLowerCase();
        if (target.pathname.toLowerCase() === '/home' && current.pathname.toLowerCase() === '/') active = true;
        if (active) { link.setAttribute('aria-current', 'page'); link.classList.add('web-nav-active'); }
    });
});


// Shared accessible confirmation modal for forms/buttons using data-confirm="..."
(function () {
    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!form || form.dataset.confirmBypass === '1') return;

        var submitter = event.submitter;
        var message = (submitter && submitter.getAttribute('data-confirm')) || form.getAttribute('data-confirm');
        if (!message) return;

        var dialog = document.getElementById('minet-confirm-dialog');
        if (!dialog || typeof dialog.showModal !== 'function') {
            if (!window.confirm(message)) event.preventDefault();
            return;
        }

        event.preventDefault();
        var msgEl = document.getElementById('minet-confirm-message');
        var okBtn = document.getElementById('minet-confirm-ok');
        var cancelBtn = document.getElementById('minet-confirm-cancel');
        if (msgEl) msgEl.textContent = message;

        function cleanup() {
            okBtn.removeEventListener('click', onConfirm);
            cancelBtn.removeEventListener('click', onCancel);
            dialog.removeEventListener('cancel', onCancel);
        }
        function onConfirm() {
            cleanup();
            dialog.close();
            form.dataset.confirmBypass = '1';
            if (typeof form.requestSubmit === 'function') {
                submitter ? form.requestSubmit(submitter) : form.requestSubmit();
            } else {
                form.submit();
            }
            delete form.dataset.confirmBypass;
        }
        function onCancel() {
            cleanup();
            if (dialog.open) dialog.close();
        }

        okBtn.addEventListener('click', onConfirm);
        cancelBtn.addEventListener('click', onCancel);
        dialog.addEventListener('cancel', onCancel);
        dialog.showModal();
    });
})();
