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
})();
