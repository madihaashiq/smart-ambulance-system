// Small helpers for the login, sign up and OTP pages. No libraries needed.
(function () {
  // 1) Show / hide password
  document.querySelectorAll('[data-toggle-password]').forEach(function (btn) {
    btn.addEventListener('click', function () {
      var input = document.getElementById(btn.getAttribute('data-toggle-password'));
      var show = input.type === 'password';
      input.type = show ? 'text' : 'password';
      btn.textContent = show ? 'Hide' : 'Show';
      btn.setAttribute('aria-pressed', show ? 'true' : 'false');
    });
  });

  // 2) Sign up: confirm password must match
  var pw = document.getElementById('Password');
  var confirm = document.getElementById('ConfirmPassword');
  if (pw && confirm) {
    var check = function () {
      confirm.setCustomValidity(confirm.value && confirm.value !== pw.value ? 'Passwords do not match' : '');
    };
    pw.addEventListener('input', check);
    confirm.addEventListener('input', check);
  }

  // 3) Sign up: simple password strength bar (the server must still check the password)
  var meter = document.getElementById('pwStrength');
  var meterText = document.getElementById('pwStrengthText');
  if (pw && meter) {
    pw.addEventListener('input', function () {
      var v = pw.value, level = 0;
      if (v.length >= 8) level = 1;
      if (level === 1 && /[a-z]/.test(v) && /[A-Z]/.test(v) && /\d/.test(v)) level = 2;
      if (level === 2 && v.length >= 10 && /[^A-Za-z0-9]/.test(v)) level = 3;
      meter.setAttribute('data-level', v ? String(level || 1) : '0');
      meterText.textContent = !v ? '' : ['Too short', 'Weak', 'Okay', 'Strong'][level];
    });
  }

  // 4) OTP page: six boxes, auto move, paste support, countdown
  var boxes = Array.prototype.slice.call(document.querySelectorAll('.otp-box'));
  if (boxes.length) {
    var hidden = document.getElementById('Code');
    var verifyBtn = document.getElementById('verifyBtn');
    var sync = function () {
      var code = boxes.map(function (b) { return b.value; }).join('');
      hidden.value = code;
      verifyBtn.disabled = code.length !== 6;
    };
    boxes.forEach(function (b, i) {
      b.addEventListener('input', function () {
        b.value = b.value.replace(/\D/g, '').slice(0, 1);
        if (b.value && i < boxes.length - 1) boxes[i + 1].focus();
        sync();
      });
      b.addEventListener('keydown', function (e) {
        if (e.key === 'Backspace' && !b.value && i > 0) boxes[i - 1].focus();
      });
      b.addEventListener('paste', function (e) {
        var text = ((e.clipboardData && e.clipboardData.getData('text')) || '').replace(/\D/g, '').slice(0, 6);
        if (!text) return;
        e.preventDefault();
        text.split('').forEach(function (c, k) { boxes[k].value = c; });
        boxes[Math.min(text.length, boxes.length - 1)].focus();
        sync();
      });
    });

    // Countdown is only for display. The real 5-minute expiry is checked on the server (OtpCodes.ExpiresAt).
    var timerEl = document.getElementById('otpTimer');
    var resendBtn = document.getElementById('resendBtn');
    var left = 300;
    var show = function () {
      var m = Math.floor(left / 60), s = left % 60;
      timerEl.textContent = (m < 10 ? '0' : '') + m + ':' + (s < 10 ? '0' : '') + s;
    };
    show();
    setInterval(function () {
      if (left > 0) { left--; show(); }
      if (left === 0) resendBtn.disabled = false;
    }, 1000);
    resendBtn.addEventListener('click', function () {
      // TODO (Arfa): call the server to create a new OTP, then restart the countdown.
      left = 300; show(); resendBtn.disabled = true;
    });
  }
})();
