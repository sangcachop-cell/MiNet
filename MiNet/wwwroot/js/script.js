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

    function initTheme() {
        applyTheme(getSavedTheme());
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initTheme);
    } else {
        initTheme();
    }

    document.addEventListener('click', function (event) {
        var btn = event.target && event.target.closest ? event.target.closest('#themeToggleBtn') : null;
        if (!btn) return;
        var next = document.documentElement.classList.contains('dark') ? 'light' : 'dark';
        try { localStorage.setItem(STORAGE_KEY, next); } catch (_) { }
        applyTheme(next);
    });
})();
