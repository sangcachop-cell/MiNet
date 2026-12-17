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
            var latestContainer = document.getElementById('post-' + postId);
            if (!latestContainer) return;
            latestContainer.outerHTML = html;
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
    var currentPath = new URL(window.location.href).pathname.toLowerCase().replace(/\/+$/, '') || '/';
    document.querySelectorAll('[data-web-nav] a').forEach(function (link) {
        var targetPath = new URL(link.href, window.location.origin).pathname.toLowerCase().replace(/\/+$/, '') || '/';
        var isHomeTarget = targetPath === '/' || targetPath === '/home' || targetPath === '/home/index';
        var isHomeCurrent = currentPath === '/' || currentPath === '/home' || currentPath === '/home/index';
        var active = (isHomeTarget && isHomeCurrent) ||
            targetPath === currentPath ||
            (targetPath === '/chat' && currentPath.indexOf('/chat/') === 0);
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

        if (dialog.open) return;
        okBtn.addEventListener('click', onConfirm);
        cancelBtn.addEventListener('click', onCancel);
        dialog.addEventListener('cancel', onCancel);
        dialog.showModal();
    });
})();

// Interactive Web Story Viewer (Prev/Next buttons, keyboard arrows, touch swipe, clickable author profile)
(function () {
    var dialog = null;
    var stories = [];
    var currentIndex = 0;
    var touchStartX = null;
    var touchStartY = null;

    function getElements() {
        dialog = document.getElementById('minet-story-viewer');
        if (!dialog) return null;
        return {
            dialog: dialog,
            progress: document.getElementById('minet-story-progress'),
            authorLink: document.getElementById('minet-story-author-link'),
            authorAvatar: document.getElementById('minet-story-author-avatar'),
            authorName: document.getElementById('minet-story-author-name'),
            time: document.getElementById('minet-story-time'),
            counter: document.getElementById('minet-story-counter'),
            image: document.getElementById('minet-story-image'),
            prevBtn: document.getElementById('minet-story-prev'),
            nextBtn: document.getElementById('minet-story-next'),
            closeBtn: document.getElementById('minet-story-close'),
            stage: document.getElementById('minet-story-stage')
        };
    }

    function collectStories() {
        var nodes = document.querySelectorAll('[data-story-trigger]');
        stories = Array.prototype.map.call(nodes, function (el) {
            return {
                userId: el.getAttribute('data-story-user-id') || '',
                src: el.getAttribute('data-story-src') || '',
                fallback: el.getAttribute('data-story-fallback') || '',
                author: el.getAttribute('data-story-author') || 'User',
                avatar: el.getAttribute('data-story-avatar') || '',
                profile: el.getAttribute('data-story-profile') || '#',
                time: el.getAttribute('data-story-time') || ''
            };
        });
    }

    function render() {
        var els = getElements();
        if (!els || stories.length === 0) return;
        if (currentIndex < 0) currentIndex = 0;
        if (currentIndex >= stories.length) currentIndex = stories.length - 1;

        var item = stories[currentIndex];
        var authorStories = stories.filter(function (s) { return s.userId && s.userId === item.userId; });
        var authorPos = authorStories.indexOf(item);
        if (authorPos < 0) {
            authorStories = [item];
            authorPos = 0;
        }

        els.authorLink.setAttribute('href', item.profile);
        els.authorLink.setAttribute('title', 'View ' + item.author + "'s profile");
        els.authorAvatar.setAttribute('src', item.avatar);
        els.authorAvatar.setAttribute('alt', item.author);
        els.authorName.textContent = item.author;
        els.time.textContent = item.time;
        if (authorStories.length > 1) {
            els.counter.textContent = (authorPos + 1) + ' / ' + authorStories.length;
            els.counter.hidden = false;
        } else {
            els.counter.textContent = '';
            els.counter.hidden = true;
        }

        els.image.onerror = function () {
            els.image.onerror = null;
            if (item.fallback) els.image.setAttribute('src', item.fallback);
        };
        els.image.setAttribute('src', item.src);
        els.image.setAttribute('alt', item.author + ' story');

        els.prevBtn.disabled = currentIndex <= 0;
        els.nextBtn.disabled = currentIndex >= stories.length - 1;

        if (els.progress) {
            els.progress.innerHTML = '';
            if (authorStories.length > 1) {
                els.progress.hidden = false;
                for (var i = 0; i < authorStories.length; i++) {
                    var seg = document.createElement('span');
                    seg.className = 'minet-story-progress-seg' + (i < authorPos ? ' is-passed' : (i === authorPos ? ' is-active' : ''));
                    els.progress.appendChild(seg);
                }
            } else {
                els.progress.hidden = true;
            }
        }
    }

    function step(delta) {
        if (!stories.length) return;
        var next = currentIndex + delta;
        if (next < 0 || next >= stories.length) return;
        currentIndex = next;
        render();
    }

    document.addEventListener('click', function (event) {
        var trigger = event.target.closest('[data-story-trigger]');
        if (trigger) {
            var els = getElements();
            if (!els) return;
            collectStories();
            var idx = parseInt(trigger.getAttribute('data-story-index') || '0', 10);
            currentIndex = isNaN(idx) ? 0 : idx;
            render();
            if (typeof els.dialog.showModal === 'function') {
                if (!els.dialog.open) els.dialog.showModal();
            } else {
                els.dialog.setAttribute('open', 'open');
            }
            return;
        }

        if (event.target.closest('#minet-story-prev')) {
            step(-1);
            return;
        }
        if (event.target.closest('#minet-story-next')) {
            step(1);
            return;
        }
        if (event.target.closest('#minet-story-close')) {
            var d = document.getElementById('minet-story-viewer');
            if (d && d.open) d.close();
            return;
        }
        if (event.target && event.target.id === 'minet-story-viewer') {
            if (event.target.open) event.target.close();
        }
    });

    document.addEventListener('keydown', function (event) {
        var d = document.getElementById('minet-story-viewer');
        if (!d || !d.open) return;
        if (event.key === 'ArrowLeft') {
            event.preventDefault();
            step(-1);
        } else if (event.key === 'ArrowRight') {
            event.preventDefault();
            step(1);
        }
    });

    document.addEventListener('touchstart', function (event) {
        if (!event.target.closest('#minet-story-stage') || !event.touches || event.touches.length !== 1) return;
        touchStartX = event.touches[0].clientX;
        touchStartY = event.touches[0].clientY;
    }, { passive: true });

    document.addEventListener('touchend', function (event) {
        if (touchStartX === null || !event.changedTouches || event.changedTouches.length !== 1) return;
        var dx = event.changedTouches[0].clientX - touchStartX;
        var dy = event.changedTouches[0].clientY - touchStartY;
        touchStartX = null;
        touchStartY = null;
        if (Math.abs(dx) >= 40 && Math.abs(dx) > Math.abs(dy)) {
            step(dx < 0 ? 1 : -1);
        }
    }, { passive: true });
})();
