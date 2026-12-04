function openPostDeleteConfirmation(postId) {
    if (window.UIkit) {
        var openDropdown = document.querySelector('.post-options-dropdown.uk-open');
        if (openDropdown) UIkit.dropdown(openDropdown).hide();
    }

    var postIdInput = document.getElementById('deleteConfirmationPostId');
    if (postIdInput) postIdInput.value = postId;

    if (window.UIkit) UIkit.modal('#postDeleteDialog').show();
}

function submitPostActionForm(form) {
    var postIdInput = form.querySelector('input[name="postId"]');
    if (!postIdInput) return;

    var postId = postIdInput.value;
    var postContainer = document.getElementById('post-' + postId);
    if (!postContainer) return;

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
        })
        .catch(function (error) {
            console.error('Post action failed:', error);
        });
}

document.addEventListener('DOMContentLoaded', function () {
    var postsContainer = document.getElementById('posts-container');
    if (!postsContainer) return;

    postsContainer.addEventListener('click', function (event) {
        var button = event.target.closest('.like-button, .favorite-button');
        if (!button) return;

        event.preventDefault();
        var form = button.closest('form');
        if (form) submitPostActionForm(form);
    });

    postsContainer.addEventListener('submit', function (event) {
        var form = event.target;
        if (!form || !form.classList) return;

        if (form.classList.contains('add-comment-form') || form.classList.contains('remove-comment-form')) {
            event.preventDefault();
            submitPostActionForm(form);
        }
    });
});
