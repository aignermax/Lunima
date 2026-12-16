/* Language switcher in the header, and on the English page a one-time hint for visitors whose
   browser prefers another language this site is translated into. Nothing redirects; the only
   thing stored is that the hint was dismissed (local storage, never sent anywhere). */
(function () {
  "use strict";

  var DISMISSED_KEY = "lunima.languageHintDismissed";

  function wireSwitcher() {
    var menu = document.querySelector("[data-lang-menu]");
    if (!menu) return;
    document.addEventListener("click", function (event) {
      if (menu.open && !menu.contains(event.target)) menu.open = false;
    });
    document.addEventListener("keydown", function (event) {
      if (event.key !== "Escape" || !menu.open) return;
      menu.open = false;
      menu.querySelector("summary").focus();
    });
    // Switching language keeps the reader at the same section.
    menu.querySelectorAll("a[hreflang]").forEach(function (link) {
      link.addEventListener("click", function () {
        if (location.hash) link.href = link.href.split("#")[0] + location.hash;
      });
    });
  }

  function preferredLanguage(offered) {
    var wanted = navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language || ""];
    for (var i = 0; i < wanted.length; i++) {
      var tag = String(wanted[i]).toLowerCase();
      var base = tag.split("-")[0];
      if (base === "en") return null;
      if (base === "zh") {
        // Simplified Chinese only: Traditional-script locales are not offered.
        if (/hant|-tw|-hk|-mo/.test(tag)) continue;
        if (offered.indexOf("zh-Hans") >= 0) return "zh-Hans";
        continue;
      }
      if (offered.indexOf(base) >= 0) return base;
    }
    return null;
  }

  function wasDismissed() {
    try { return !!localStorage.getItem(DISMISSED_KEY); } catch (e) { return false; }
  }

  function remember() {
    try { localStorage.setItem(DISMISSED_KEY, "1"); } catch (e) { /* private mode: hide for now */ }
  }

  function showHint() {
    var bar = document.getElementById("lang-hint");
    var source = document.getElementById("lang-hints");
    if (!bar || !source || wasDismissed()) return;
    var hints = JSON.parse(source.textContent);
    var language = preferredLanguage(Object.keys(hints));
    if (!language) return;
    var hint = hints[language];
    var row = bar.querySelector(".lang-hint-row");
    row.setAttribute("lang", language);
    bar.setAttribute("aria-label", hint.label);
    bar.querySelector("[data-hint-text]").textContent = hint.text;
    var link = bar.querySelector("[data-hint-link]");
    link.textContent = hint.link;
    link.setAttribute("href", hint.href);
    link.setAttribute("hreflang", language);
    var close = bar.querySelector("[data-hint-dismiss]");
    close.setAttribute("aria-label", hint.dismiss);
    close.setAttribute("title", hint.dismiss);
    close.addEventListener("click", function () {
      remember();
      bar.hidden = true;
    });
    bar.hidden = false;
  }

  wireSwitcher();
  showHint();
})();
