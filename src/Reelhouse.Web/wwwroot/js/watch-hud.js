// Hides the title bar and the track pickers on the watch page after a few quiet seconds, and shows them again on
// any movement, touch or key press. The video's own controls are left alone. Nothing hides while focus is inside a
// picker, or while the video is paused.
(function () {
  var timer = 0;
  var IDLE_MS = 3000;

  function stage() { return document.querySelector("[data-watch-stage]"); }

  function wake() {
    var el = stage();
    if (!el) { return; }
    el.classList.remove("is-idle");
    window.clearTimeout(timer);
    timer = window.setTimeout(sleep, IDLE_MS);
  }

  function sleep() {
    var el = stage();
    if (!el) { return; }
    var video = el.querySelector("video");
    if (!video || video.paused || el.contains(document.activeElement) && document.activeElement.matches("select, button, a")) { return; }
    el.classList.add("is-idle");
  }

  ["mousemove", "pointerdown", "touchstart", "keydown"].forEach(function (name) {
    document.addEventListener(name, wake, { passive: true });
  });
  document.addEventListener("play", wake, true);
  document.addEventListener("pause", wake, true);
})();
