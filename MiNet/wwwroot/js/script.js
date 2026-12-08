// Theme toggle persisted in localStorage ('minet-theme': 'light' | 'dark')
(function () {
    var STORAGE_KEY = 'minet-theme';

    function applyTheme(theme) {
        var isDark = theme === 'dark';
        document.documentElement.classList.toggle('dark', isDark);

        var btn = document.getElementById('themeToggleBtn');
        if (btn) {
            btn.setAttribute('aria-pressed', isDark ? 'true' : 'false');
            btn.setAttribute('title', isDark ? 'Switch to light mode' : 'Switch to dark mode');
            var sun = btn.querySelector('[data-theme-icon="sun"]');
            var moon = btn.querySelector('[data-theme-icon="moon"]');
            if (sun) sun.classList.toggle('hidden', !isDark);
            if (moon) moon.classList.toggle('hidden', isDark);
        }
    }

    function getSavedTheme() {
        try {
            return localStorage.getItem(STORAGE_KEY) === 'dark' ? 'dark' : 'light';
        } catch (_) {
            return 'light';
        }
    }

    function toggleTheme(event) {
        if (event) {
            event.preventDefault();
            event.stopPropagation();
        }
        var next = document.documentElement.classList.contains('dark') ? 'light' : 'dark';
        try { localStorage.setItem(STORAGE_KEY, next); } catch (_) { }
        applyTheme(next);
    }

    function initTheme() {
        applyTheme(getSavedTheme());
        var btn = document.getElementById('themeToggleBtn');
        if (btn && !btn.dataset.themeBound) {
            btn.dataset.themeBound = '1';
            btn.addEventListener('click', toggleTheme);
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initTheme);
    } else {
        initTheme();
    }

    document.addEventListener('click', function (event) {
        var path = event.composedPath ? event.composedPath() : [];
        var btn = null;
        for (var i = 0; i < path.length; i++) {
            if (path[i] && path[i].id === 'themeToggleBtn') {
                btn = path[i];
                break;
            }
        }
        if (!btn && event.target && event.target.closest) {
            btn = event.target.closest('#themeToggleBtn');
        }
        if (!btn || btn.dataset.themeBound) return;
        toggleTheme(event);
    });
})();
