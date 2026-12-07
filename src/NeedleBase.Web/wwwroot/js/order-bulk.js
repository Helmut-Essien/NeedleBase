// Orders bulk bar (web-plan O3): live "N selected" as boxes are ticked.
// The form still posts without this file; the confirm step shows the real count.
(function () {
  "use strict";

  var form = document.getElementById("order-bulk");
  if (!form) {
    return;
  }

  var count = form.querySelector("[data-bulk-count]");

  function boxes() {
    return form.querySelectorAll("[data-bulk-id]");
  }

  function refresh() {
    var n = 0;
    boxes().forEach(function (box) {
      if (box.checked) {
        n += 1;
      }
    });
    if (count) {
      count.textContent = n === 1 ? "1 selected" : n + " selected";
    }
  }

  form.addEventListener("change", refresh);
  form.addEventListener("reset", function () {
    window.setTimeout(refresh, 0);
  });
  refresh();
})();
