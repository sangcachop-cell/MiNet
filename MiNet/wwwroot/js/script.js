// Keep light surface theme consistent across views and prevent OS/localStorage dark-mode text collisions
document.documentElement.classList.remove('dark');

// add post upload image
var addPostUrlEl = document.getElementById('addPostUrl');
if (addPostUrlEl) {
    addPostUrlEl.addEventListener('change', function () {
        if (this.files[0]) {
            var picture = new FileReader();
            picture.readAsDataURL(this.files[0]);
            picture.addEventListener('load', function (event) {
                document.getElementById('addPostImage').setAttribute('src', event.target.result);
                document.getElementById('addPostImage').style.display = 'block';
            });
        }
    });
}

// Create Status upload image
var createStatusUrlEl = document.getElementById('createStatusUrl');
if (createStatusUrlEl) {
    createStatusUrlEl.addEventListener('change', function () {
        if (this.files[0]) {
            var picture = new FileReader();
            picture.readAsDataURL(this.files[0]);
            picture.addEventListener('load', function (event) {
                document.getElementById('createStatusImage').setAttribute('src', event.target.result);
                document.getElementById('createStatusImage').style.display = 'block';
            });
        }
    });
}

// create product upload image
var createProductUrlEl = document.getElementById('createProductUrl');
if (createProductUrlEl) {
    createProductUrlEl.addEventListener('change', function () {
        if (this.files[0]) {
            var picture = new FileReader();
            picture.readAsDataURL(this.files[0]);
            picture.addEventListener('load', function (event) {
                document.getElementById('createProductImage').setAttribute('src', event.target.result);
                document.getElementById('createProductImage').style.display = 'block';
            });
        }
    });
}