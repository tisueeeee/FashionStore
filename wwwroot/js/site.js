// Live preview for every <input type="file" data-preview="ID"> (see Views/Shared/_ImageUpload.cshtml).
// Shows the chosen picture immediately (click it to open full size in a new tab) and checks type/size
// before the upload; the server re-checks everything again.
(function () {
  var MAX = 15 * 1024 * 1024;
  var OK = ['image/jpeg', 'image/png', 'image/webp'];

  document.addEventListener('change', function (e) {
    var input = e.target;
    if (!input.matches || !input.matches('input[type=file][data-preview]')) return;

    var id = input.getAttribute('data-preview');
    var link = document.getElementById(id + '-link');
    var img = document.getElementById(id + '-img');
    var msg = document.getElementById(id + '-msg');
    var original = input.getAttribute('data-original') || '';
    msg.textContent = '';

    var file = input.files && input.files[0];
    if (!file) { // cleared: go back to the saved picture (if any)
      if (original) { img.src = original; link.href = original; link.hidden = false; } else { link.hidden = true; }
      return;
    }
    if (OK.indexOf(file.type) < 0) { input.value = ''; msg.textContent = 'Only JPG, PNG or WEBP images are allowed.'; return; }
    if (file.size > MAX) { input.value = ''; msg.textContent = 'The image must be 15 MB or smaller.'; return; }

    var url = URL.createObjectURL(file);
    img.src = url; link.href = url; link.hidden = false;
    link.classList.remove('is-removed');
  });

  // "Remove current image" checkbox greys out the saved picture.
  document.addEventListener('change', function (e) {
    var box = e.target;
    if (!box.matches || !box.matches('input[type=checkbox][data-remove-for]')) return;
    var link = document.getElementById(box.getAttribute('data-remove-for') + '-link');
    if (link) link.classList.toggle('is-removed', box.checked);
  });

  // Show / hide password visibility toggle
  document.addEventListener('click', function (e) {
    var btn = e.target.closest('.toggle-pwd-btn');
    if (!btn) return;
    e.preventDefault();
    var wrapper = btn.closest('.password-wrapper');
    if (!wrapper) return;
    var input = wrapper.querySelector('input');
    if (!input) return;

    var isPassword = input.type === 'password';
    input.type = isPassword ? 'text' : 'password';
    btn.setAttribute('aria-label', isPassword ? 'Hide password' : 'Show password');
    btn.innerHTML = isPassword
      ? '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19m-6.72-1.07a3 3 0 1 1-4.24-4.24"></path><line x1="1" y1="1" x2="23" y2="23"></line></svg>'
      : '<svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"></path><circle cx="12" cy="12" r="3"></circle></svg>';
  });
})();
