/* The browser version on the landing page.
   - Everything marked data-web-app stays hidden until app/index.html answers, so a site
     deployed without the app shows no dead link. Then the browser button becomes the hero's
     primary action and Download steps back to a secondary one.
   - Phones and tablets cannot use the editor: there the button offers to send the link to a
     computer (share sheet, or the clipboard) instead.
   - Resting the pointer on a browser button (or pressing it) warms the browser's cache with
     the app's files listed in app/prefetch.txt (written by the Pages workflow), so the click
     starts faster. A pointer just passing over, keyboard focus, or a visitor who asked to save
     data fetches nothing.
   Same-origin requests only: nothing leaves lunima.org. */
(function () {
  "use strict";

  // Relative to this script, so the translated pages in docs/<lang>/ reach the same app.
  var script = document.currentScript;
  var APP = script ? new URL("../app/", script.src).href : new URL("app/", document.baseURI).href;
  var appUrl = APP;
  var STRINGS = readStrings();
  // Touch-only devices of any size and orientation: no mouse, no hover.
  var handheld = !!(window.matchMedia && window.matchMedia("(pointer: coarse) and (hover: none)").matches);
  var HOVER_INTENT_MS = 180;
  var MAX_PREFETCH = 400;

  // Texts of the page's language (docs/_i18n via scripts/web/build_landing.py); English fallback.
  function readStrings() {
    var source = document.getElementById("site-i18n");
    try { return source ? JSON.parse(source.textContent) : {}; } catch (e) { return {}; }
  }

  function localized(key, fallback) {
    return typeof STRINGS[key] === "string" ? STRINGS[key] : fallback;
  }

  function all(selector) {
    return Array.prototype.slice.call(document.querySelectorAll(selector));
  }

  function showWebApp() {
    all("[data-web-app]").forEach(function (el) { el.hidden = false; });
    all(".hero [data-release-cta]").forEach(function (el) {
      el.classList.remove("btn-primary");
      el.classList.add("btn-ghost");
    });
    if (handheld) offerToComputer();
    else warmOnIntent();
    wireCopyButtons();
  }

  function offerToComputer() {
    all("[data-web-mobile]").forEach(function (el) { el.hidden = false; });
    var status = document.querySelector("[data-web-mobile-status]");
    function say(text) { if (status) status.textContent = text; }
    function copyOrShow() {
      copyText(appUrl).then(function () {
        say(localized("js.link_copied", "Link copied — open it on your computer."));
      }, function () {
        // No clipboard: show the address to type or select; never send a phone into the editor.
        say(localized("js.open_on_computer", "Open this address on your computer: {url}").replace("{url}", appUrl));
      });
    }
    all("[data-web-app-cta]").forEach(function (button) {
      button.textContent = localized("js.send_link", "Send the link to your computer");
      button.setAttribute("role", "button");
      button.addEventListener("click", function (event) {
        event.preventDefault();
        var data = { title: "Lunima", text: localized("js.share_text", "Photonic chip design in the browser — open this on a computer:"), url: appUrl };
        if (!navigator.share) {
          copyOrShow();
          return;
        }
        navigator.share(data).catch(function (error) {
          if (!error || error.name !== "AbortError") copyOrShow();
        });
      });
    });
  }

  var warmed = false;

  function saveData() {
    var connection = navigator.connection;
    return !!(connection && (connection.saveData || /(^|-)2g$/.test(connection.effectiveType || "")));
  }

  function warm() {
    if (warmed || saveData()) return;
    warmed = true;
    fetch(APP + "prefetch.txt").then(function (response) {
      return response.ok ? response.text() : "";
    }).then(function (text) {
      text.split("\n").map(function (line) { return line.trim(); })
        .filter(function (line) { return line && line.indexOf("..") < 0 && line.charAt(0) !== "/" && line.indexOf(":") < 0; })
        .slice(0, MAX_PREFETCH)
        .forEach(function (path) {
          var link = document.createElement("link");
          link.rel = "prefetch";
          link.href = APP + path;
          document.head.appendChild(link);
        });
    }).catch(function () {});
  }

  function warmOnIntent() {
    all("[data-web-app-cta]").forEach(function (link) {
      var timer = 0;
      link.addEventListener("pointerenter", function () {
        clearTimeout(timer);
        timer = setTimeout(warm, HOVER_INTENT_MS);
      });
      link.addEventListener("pointerleave", function () { clearTimeout(timer); });
      link.addEventListener("pointerdown", warm, { passive: true });
    });
  }

  function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) return navigator.clipboard.writeText(text);
    return Promise.reject(new Error("clipboard unavailable"));
  }

  function wireCopyButtons() {
    all("[data-copy-from]").forEach(function (button) {
      var source = document.getElementById(button.getAttribute("data-copy-from"));
      if (!source) return;
      var label = button.textContent;
      button.addEventListener("click", function () {
        copyText(source.textContent.trim()).then(function () {
          button.textContent = localized("js.copied", "Copied");
        }, function () {
          button.textContent = localized("js.select_copy", "Select and copy the text");
        }).then(function () {
          setTimeout(function () { button.textContent = label; }, 2200);
        });
      });
    });
  }

  fetch(APP + "index.html", { method: "HEAD", cache: "no-store" }).then(function (response) {
    if (response.ok) showWebApp();
  }).catch(function () {});
})();
