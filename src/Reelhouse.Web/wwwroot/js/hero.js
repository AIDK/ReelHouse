// The home hero: rotates the featured titles every 8 seconds, with previous/next, one bar per title and a
// pause button. Rotation pauses while the pointer is over the hero or focus is inside it, and while the tab is
// hidden. With the reduced-motion setting on, it never rotates by itself; the buttons still work.
// One delegated listener and one timer, so it keeps working when Blazor re-renders or navigates.
(function () {
  var TICK = 100;
  var state = new WeakMap();
  var reducedQuery = window.matchMedia("(prefers-reduced-motion: reduce)");

  function get(hero) {
    var s = state.get(hero);
    if (!s) {
      s = { elapsed: 0, hover: false, focus: false, userPaused: false };
      state.set(hero, s);
    }
    return s;
  }

  function slides(hero) {
    return Array.prototype.slice.call(hero.querySelectorAll(".hero-slide"));
  }

  function current(hero) {
    var list = slides(hero);
    for (var i = 0; i < list.length; i++) {
      if (list[i].classList.contains("is-active")) {
        return i;
      }
    }
    return 0;
  }

  function show(hero, index) {
    var list = slides(hero);
    if (list.length < 2) {
      return;
    }
    index = (index + list.length) % list.length;
    var dots = hero.querySelectorAll(".hero-dot");
    list.forEach(function (slide, i) {
      var on = i === index;
      slide.classList.toggle("is-active", on);
      if (on) {
        slide.removeAttribute("inert");
      } else {
        slide.setAttribute("inert", "");
      }
    });
    Array.prototype.forEach.call(dots, function (dot, i) {
      var on = i === index;
      dot.classList.toggle("is-active", on);
      if (on) {
        dot.setAttribute("aria-current", "true");
      } else {
        dot.removeAttribute("aria-current");
      }
    });
    get(hero).elapsed = 0;
    hero.style.setProperty("--hero-progress", "0");
  }

  function running(hero, s) {
    return !reducedQuery.matches && !s.userPaused && !s.hover && !s.focus && !document.hidden;
  }

  setInterval(function () {
    Array.prototype.forEach.call(document.querySelectorAll("[data-hero]"), function (hero) {
      var list = slides(hero);
      if (list.length < 2) {
        return;
      }
      var s = get(hero);
      var interval = Number(hero.dataset.interval) || 8000;
      if (reducedQuery.matches) {
        hero.removeAttribute("data-hero-timed");
        hero.style.setProperty("--hero-progress", "1");
        return;
      }
      hero.setAttribute("data-hero-timed", "");
      if (!running(hero, s)) {
        return;
      }
      s.elapsed += TICK;
      if (s.elapsed >= interval) {
        show(hero, current(hero) + 1);
      } else {
        hero.style.setProperty("--hero-progress", String(s.elapsed / interval));
      }
    });
  }, TICK);

  document.addEventListener("click", function (event) {
    var button = event.target.closest("[data-hero-dir], [data-hero-go], [data-hero-toggle]");
    var hero = button && button.closest("[data-hero]");
    if (!hero) {
      return;
    }
    if (button.hasAttribute("data-hero-toggle")) {
      var s = get(hero);
      s.userPaused = !s.userPaused;
      button.setAttribute("aria-pressed", String(s.userPaused));
      button.setAttribute("aria-label", s.userPaused ? "Resume rotation" : "Pause rotation");
    } else if (button.hasAttribute("data-hero-go")) {
      show(hero, Number(button.dataset.heroGo));
    } else {
      show(hero, current(hero) + Number(button.dataset.heroDir));
    }
  });

  document.addEventListener("pointerover", function (event) {
    var hero = event.target.closest && event.target.closest("[data-hero]");
    if (hero && event.pointerType !== "touch") {
      get(hero).hover = true;
    }
  });
  document.addEventListener("pointerout", function (event) {
    var hero = event.target.closest && event.target.closest("[data-hero]");
    if (hero && !hero.contains(event.relatedTarget)) {
      get(hero).hover = false;
    }
  });
  document.addEventListener("focusin", function (event) {
    var hero = event.target.closest && event.target.closest("[data-hero]");
    // Only keyboard focus pauses the rotation, so clicking a button with the mouse does not stop it for good.
    if (hero && event.target.matches(":focus-visible")) {
      get(hero).focus = true;
    }
  });
  document.addEventListener("focusout", function (event) {
    var hero = event.target.closest && event.target.closest("[data-hero]");
    if (hero && !hero.contains(event.relatedTarget)) {
      get(hero).focus = false;
    }
  });
})();
