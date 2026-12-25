// Selects the text of a read-only box when it gets focus, so a link can be copied with one click.
// Done here instead of an inline onfocus attribute because the Content Security Policy blocks inline handlers.
document.addEventListener('focusin', function (event) {
    var target = event.target;
    if (target instanceof HTMLInputElement && target.hasAttribute('data-select-on-focus')) {
        target.select();
    }
});
