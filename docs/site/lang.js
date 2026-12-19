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
    // Tabbing past the last language closes the list instead of leaving it open over the page.
    menu.addEventListener("focusout", function (event) {
      if (menu.open && !menu.contains(event.relatedTarget)) menu.open = false;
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
        // Simplified Chinese only. An explicit script subtag decides (zh-Hans-HK is Simplified);
        // without one, the regions that write Traditional Chinese are not offered.
        var simplified = /-hans(-|$)/.test(tag) || (!/-hant(-|$)/.test(tag) && !/-(tw|hk|mo)(-|$)/.test(tag));
        if (simplified && offered.indexOf("zh-Hans") >= 0) return "zh-Hans";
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
      // The focused button just disappeared: continue at the language switcher, where the
      // choice the hint offered stays available.
      var switcher = document.querySelector("[data-lang-menu] summary");
      if (switcher) switcher.focus();
    });
    bar.hidden = false;
  }

  wireSwitcher();
  showHint();
})();
