// Shop display TV board (web-production P6): refresh every 60s. CSP-safe (no inline script).
(function () {
  "use strict";
  var root = document.querySelector("[data-nb-display]");
  if (!root) return;
  var url = root.getAttribute("data-board-url");
  if (!url) return;

  var pollId = 0;

  function showOff(message) {
    if (pollId) {
      clearInterval(pollId);
      pollId = 0;
    }
    document.body.innerHTML =
      '<main class="nb-display-shell"><div class="nb-display-off" role="status"><p class="nb-display-off__msg">' +
      escapeHtml(message || "This display has been switched off.") +
      "</p></div></main>";
  }

  function escapeHtml(s) {
    return String(s)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function rowHtml(row, showDue) {
    var meta =
      showDue && row.dueDateDisplay
        ? '<span class="nb-display-list__meta">' + escapeHtml(row.dueDateDisplay) + "</span>"
        : "";
    return (
      '<li class="nb-display-list__item"><span class="nb-display-list__main">#' +
      escapeHtml(row.displayRef) +
      " · " +
      escapeHtml(row.customerFirstName) +
      "</span>" +
      meta +
      "</li>"
    );
  }

  function sectionHtml(title, rows, total, truncated, overdue) {
    var id = "sec-" + title.replace(/\s+/g, "-");
    var cls = "nb-display-section" + (overdue ? " nb-display-section--overdue" : "");
    var body;
    if (total === 0) {
      body = '<p class="nb-display-section__empty">None.</p>';
    } else {
      var showDue = overdue || title.indexOf("Ready") === 0;
      body =
        '<ul class="nb-display-list">' +
        (rows || []).map(function (r) {
          return rowHtml(r, showDue);
        }).join("") +
        "</ul>";
      if (truncated) {
        var more = total - (rows ? rows.length : 0);
        if (more > 0) body += '<p class="nb-display-section__more">and ' + more + " more</p>";
      }
    }
    return (
      '<section class="' +
      cls +
      '" aria-labelledby="' +
      id +
      '"><h2 id="' +
      id +
      '" class="nb-display-section__title">' +
      escapeHtml(title) +
      " (" +
      total +
      ")</h2>" +
      body +
      "</section>"
    );
  }

  function render(board) {
    var shop = document.querySelector(".nb-display__shop");
    var updated = document.querySelector(".nb-display__updated");
    if (shop) shop.textContent = board.shopName || "";
    if (updated) updated.textContent = "Updated " + (board.updatedDisplay || "");

    var grid = document.querySelector(".nb-display__grid");
    var empty = document.querySelector(".nb-display-empty");
    if (board.isEmpty) {
      if (grid) grid.remove();
      if (!empty) {
        var p = document.createElement("p");
        p.className = "nb-display-empty";
        p.textContent = "Nothing due today.";
        root.appendChild(p);
      }
      return;
    }
    if (empty) empty.remove();
    var html =
      sectionHtml("Due today", board.dueToday, board.dueTodayTotal, board.dueTodayTruncated, false) +
      sectionHtml("Overdue", board.overdue, board.overdueTotal, board.overdueTruncated, true) +
      sectionHtml("Ready to collect", board.ready, board.readyTotal, board.readyTruncated, false);
    if (!grid) {
      grid = document.createElement("div");
      grid.className = "nb-display__grid";
      root.appendChild(grid);
    }
    grid.innerHTML = html;
  }

  function tick() {
    fetch(url, { credentials: "same-origin", headers: { Accept: "application/json" } })
      .then(function (r) {
        return r.json();
      })
      .then(function (data) {
        if (!data || data.off) {
          showOff(data && data.message);
          return;
        }
        if (data.board) render(data.board);
      })
      .catch(function () {
        /* keep last good board; try again next minute */
      });
  }

  pollId = setInterval(tick, 60000);
})();
