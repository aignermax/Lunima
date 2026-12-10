/* The browser version on the landing page.
   - Everything marked data-web-app stays hidden until app/index.html answers, so a site
     deployed without the app shows no dead link. Then the browser button becomes the hero's
     primary action and Download steps back to a secondary one.
   - Phones and tablets cannot use the editor: there the button offers to send the link to a
     computer (share sheet, or the clipboard) instead.
   - Pointing at a browser button warms the browser's cache with the app's files listed in
     app/prefetch.txt (written by the Pages workflow), so the click starts faster. Nothing is
     fetched for visitors who never show that intent, or who asked to save data.
   Same-origin requests only: nothing leaves lunima.org. */
(function () {
  "use strict";

  var APP = "app/";
  var appUrl = new URL(APP, document.baseURI).href;
  var handheld = !!(window.matchMedia && window.matchMedia("(pointer: coarse) and (max-width: 900px)").matches);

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
    all("[data-web-app-cta]").forEach(function (button) {
      button.textContent = "Send the link to your computer";
      button.addEventListener("click", function (event) {
        event.preventDefault();
        var data = { title: "Lunima", text: "Photonic chip design in the browser — open this on a computer:", url: appUrl };
        if (navigator.share) {
          navigator.share(data).catch(function () {});
          return;
        }
        copyText(appUrl).then(function () {
          button.textContent = "Link copied — open it on your computer";
        }, function () {
          window.location.href = appUrl;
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
        .filter(function (line) { return line && line.indexOf("..") < 0 && line.charAt(0) !== "/"; })
        .forEach(function (path) {
          var link = document.createElement("link");
          link.rel = "prefetch";
          link.href = APP + path;
          document.head.appendChild(link);
        });
    }).catch(function () {});
  }

  function warmOnIntent() {
    all('[data-web-app-cta], a[href="app/"]').forEach(function (link) {
      ["pointerenter", "focus", "touchstart"].forEach(function (type) {
        link.addEventListener(type, warm, { once: true, passive: true });
      });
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
          button.textContent = "Copied";
        }, function () {
          button.textContent = "Select and copy the text";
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
