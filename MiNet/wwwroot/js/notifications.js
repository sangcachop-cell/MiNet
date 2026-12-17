(() => {
    'use strict';
    function initialize() {
        const badge = document.getElementById('notificationsCount');
        const button = document.getElementById('notificationsBtn');
        const dropdown = document.getElementById('notification-dropdown');
        const feedback = document.getElementById('notification-error');
        if (!badge || !button || !dropdown) return;
        let revision = 0, countRequest = 0, listRequest = 0, listRequested = false;
        let readQueue = Promise.resolve();
        const pendingReads = new Map();
        const errors = {read: '', list: '', count: '', live: ''};
        function showError(scope, message) {
            errors[scope] = message;
            if (feedback) {
                feedback.textContent = Object.values(errors).find(Boolean) || '';
                feedback.hidden = !feedback.textContent;
            }
        }
        function applyCount(count) {
            if (!Number.isSafeInteger(count) || count < 0) return false;
            badge.textContent = String(count);
            return true;
        }
        async function loadCount() {
            const request = ++countRequest, before = revision;
            try {
                const response = await fetch('/Notifications/GetCount', {cache: 'no-store', credentials: 'same-origin'});
                if (!response.ok || response.redirected) throw new Error('Count request failed.');
                const count = await response.json();
                if (request === countRequest && before === revision) {
                    if (!applyCount(count)) throw new Error('Invalid notification count.');
                    showError('count', '');
                }
            } catch (_) {
                if (request === countRequest && before === revision)
                    showError('count', 'Notifications could not be refreshed. Please try again.');
            }
        }
        async function loadList() {
            listRequested = true;
            const request = ++listRequest, before = revision;
            try {
                const response = await fetch('/Notifications/GetNotifications', {cache: 'no-store', credentials: 'same-origin'});
                if (!response.ok || response.redirected) throw new Error('List request failed.');
                const html = await response.text();
                if (request === listRequest && before === revision) {
                    dropdown.innerHTML = html;
                    showError('list', '');
                }
            } catch (_) {
                if (request === listRequest && before === revision)
                    showError('list', 'Notifications could not be loaded. Please try again.');
            }
        }
        function markRead(value) {
            const id = Number(value);
            if (!Number.isSafeInteger(id) || id <= 0) return Promise.resolve(false);
            if (pendingReads.has(id)) return pendingReads.get(id);
            // Serialize mutations so each returned partial includes the preceding successful reads.
            const mutation = readQueue.then(async () => {
                const before = revision;
                ++listRequest;
                try {
                    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
                    const response = await fetch('/Notifications/SetNotificationAsRead?notificationId=' + encodeURIComponent(id), {
                        method: 'POST', credentials: 'same-origin', headers: {'RequestVerificationToken': token}
                    });
                    if (!response.ok || response.redirected) throw new Error('Read request failed.');
                    const html = await response.text();
                    const refreshList = before !== revision;
                    ++revision;
                    ++listRequest;
                    if (!refreshList) {
                        dropdown.innerHTML = html;
                        showError('list', '');
                    }
                    showError('read', '');
                    return {success: true, refreshList};
                } catch (_) {
                    showError('read', 'The notification could not be marked as read. Please try again.');
                    return {success: false};
                }
            });
            // A delayed count/list GET must not block the next mutation.
            readQueue = mutation.then(() => {});
            const operation = mutation.then(result => {
                if (!result.success) return false;
                // Each loader handles its own errors; navigation depends only on the mutation.
                void loadCount();
                if (result.refreshList) void loadList();
                return true;
            }).finally(() => pendingReads.delete(id));
            pendingReads.set(id, operation);
            return operation;
        }
        window.setNotificationAsRead = markRead;
        button.addEventListener('click', loadList);
        dropdown.addEventListener('click', async event => {
            const link = event.target.closest?.('a[data-notification-id]');
            if (!link || event.button > 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
            event.preventDefault();
            if (await markRead(Number(link.dataset.notificationId))) window.location.assign(link.href);
        });
        function refresh() {
            ++revision;
            showError('live', '');
            return Promise.all([loadCount(), listRequested ? loadList() : Promise.resolve()]);
        }
        loadCount();
        window.addEventListener('online', refresh);
        if (!window.signalR) return;
        const connection = new signalR.HubConnectionBuilder().withUrl('/notificationHub').withAutomaticReconnect().build();
        connection.on('ReceiveNotification', count => {
            if (!applyCount(count)) return;
            ++revision;
            showError('count', '');
            showError('live', '');
            if (listRequested) loadList();
        });
        connection.onreconnected(refresh);
        // Fetch after start as well: an event may be missed between the initial GET and subscription.
        connection.start().then(refresh).catch(() => showError('live', 'Live notifications are disconnected. Please refresh to reconnect.'));
    }
    document.addEventListener('DOMContentLoaded', initialize);
})();
