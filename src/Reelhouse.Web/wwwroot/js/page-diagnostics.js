// Shows what went wrong when a page ends up blank or a script fails, so a phone (where no developer tools are
// at hand) can report it. Nothing is sent anywhere: the text only appears on this device's screen.
(function () {
    var problems = [];
    var box = null;

    function note(text) {
        if (problems.length < 8 && problems.indexOf(text) === -1) {
            problems.push(text);
        }
    }

    window.addEventListener('error', function (e) {
        note('Script error: ' + (e.message || 'unknown') + (e.filename ? ' (' + e.filename.split('/').pop() + ':' + e.lineno + ')' : ''));
    });
    window.addEventListener('unhandledrejection', function (e) {
        note('Rejected: ' + String(e.reason && e.reason.message ? e.reason.message : e.reason));
    });
    document.addEventListener('securitypolicyviolation', function (e) {
        note('Blocked by the security policy: ' + e.violatedDirective + ' ' + (e.blockedURI || ''));
    });

    function show() {
        var blank = !document.body || (document.body.innerText || '').trim().length === 0;
        if (problems.length === 0 && !blank) {
            return;
        }
        if (box) {
            return;
        }
        box = document.createElement('pre');
        box.setAttribute('role', 'alert');
        box.style.cssText = 'position:fixed;left:0;right:0;bottom:0;margin:0;padding:12px;background:#fff3cd;color:#000;' +
            'font:13px/1.4 monospace;white-space:pre-wrap;z-index:2147483647;max-height:50vh;overflow:auto';
        box.textContent = 'Reelhouse could not show this page properly.\n' +
            (blank ? 'The page is empty.\n' : '') +
            problems.join('\n') + '\n' + navigator.userAgent;
        document.documentElement.appendChild(box);
    }

    // Not tied to the load event: a page that never finishes loading should still report.
    setTimeout(show, 8000);
})();
