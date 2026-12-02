// New order garment rows (web-plan WC3): add/remove rows without a page post and keep the summary totals live.
// Progressive enhancement only — the same buttons post to the server (Add/Remove garment handlers), which
// re-renders identical rows, so the form works fully without this file.
(function () {
  "use strict";

  var form = document.getElementById("order-form");
  if (!form) {
    return;
  }

  var host = form.querySelector("[data-line-rows]");
  if (!host) {
    return;
  }

  function rows() {
    return Array.prototype.slice.call(host.querySelectorAll("[data-line-row]"));
  }

  function reindex() {
    rows().forEach(function (row, i) {
      row.querySelectorAll("[name]").forEach(function (input) {
        input.name = input.name.replace(/Lines\[\d+\]/, "Lines[" + i + "]");
        if (input.id) {
          input.id = input.id.replace(/-\d+$/, "-" + i);
        }
      });
      var title = row.querySelector("[data-line-title]");
      if (title) {
        title.textContent = "Garment " + (i + 1);
      }
      row.querySelectorAll("label[for]").forEach(function (label) {
        label.htmlFor = label.htmlFor.replace(/-\d+$/, "-" + i);
      });
    });
  }

  function parseMoney(text) {
    if (!text) {
      return 0;
    }
    var cleaned = String(text).replace(/GH₵|GH¢|GHS|GHC/gi, "").replace(/[\s ]/g, "");
    if (cleaned.indexOf(",") >= 0 && /^\d{1,3}(,\d{3})+(\.\d{1,2})?$/.test(cleaned)) {
      cleaned = cleaned.replace(/,/g, "");
    } else if (cleaned.indexOf(",") >= 0 && cleaned.indexOf(".") < 0) {
      cleaned = cleaned.replace(",", ".");
    }
    var value = parseFloat(cleaned);
    return isNaN(value) || value < 0 ? 0 : value;
  }

  function format(amount) {
    return "GH₵ " + amount.toLocaleString("en-GB", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  function updateTotals() {
    var total = 0;
    rows().forEach(function (row) {
      var qtyInput = row.querySelector("[data-line-qty]");
      var priceInput = row.querySelector("[data-line-price]");
      var qty = parseInt(qtyInput && qtyInput.value, 10);
      if (isNaN(qty) || qty < 1) {
        qty = qtyInput && qtyInput.value ? 0 : 1;
      }
      total += qty * parseMoney(priceInput && priceInput.value);
    });

    var depositInput = form.querySelector("[data-deposit-amount]");
    var deposit = depositInput ? parseMoney(depositInput.value) : 0;

    var totalEl = document.querySelector("[data-summary-total]");
    if (totalEl) {
      totalEl.textContent = format(total);
    }
    var depositEl = document.querySelector("[data-summary-deposit]");
    if (depositEl) {
      depositEl.textContent = format(deposit);
    }
    var leftEl = document.querySelector("[data-summary-left]");
    if (leftEl) {
      leftEl.textContent = format(Math.max(0, total - deposit));
    }
  }

  var addButton = form.querySelector("[data-line-add]");
  if (addButton) {
    addButton.addEventListener("click", function (event) {
      event.preventDefault();
      var current = rows();
      if (current.length === 0) {
        return;
      }
      var clone = current[current.length - 1].cloneNode(true);
      clone.querySelectorAll("input, select, textarea").forEach(function (input) {
        if (input.tagName === "SELECT") {
          input.selectedIndex = 0;
        } else if (input.getAttribute("data-line-qty") !== null) {
          input.value = "1";
        } else {
          input.value = "";
        }
      });
      clone.querySelectorAll(".invalid-feedback").forEach(function (el) {
        el.remove();
      });
      host.appendChild(clone);
      reindex();
      updateTotals();
      var garment = clone.querySelector("[data-line-garment]");
      if (garment) {
        garment.focus();
      }
    });
  }

  host.addEventListener("click", function (event) {
    var button = event.target.closest("[data-line-remove]");
    if (!button) {
      return;
    }
    event.preventDefault();
    if (rows().length <= 1) {
      return;
    }
    var row = button.closest("[data-line-row]");
    if (row) {
      row.remove();
      reindex();
      updateTotals();
    }
  });

  form.addEventListener("input", function (event) {
    if (event.target.closest("[data-line-row]") || event.target.hasAttribute("data-deposit-amount")) {
      updateTotals();
    }
  });
})();
