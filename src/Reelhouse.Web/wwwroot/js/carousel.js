// Scrolls a poster row when its previous or next button is pressed. Uses one delegated listener so it keeps
// working when Blazor re-renders the page. Respects the reduced-motion setting.
document.addEventListener("click", function (event) {
  var button = event.target.closest("[data-carousel-dir]");
  if (!button) {
    return;
  }

  var row = button.closest(".row");
  var track = row && row.querySelector(".poster-row");
  if (!track) {
    return;
  }

  var reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  track.scrollBy({
    left: Number(button.dataset.carouselDir) * track.clientWidth * 0.85,
    behavior: reduced ? "auto" : "smooth"
  });
});
