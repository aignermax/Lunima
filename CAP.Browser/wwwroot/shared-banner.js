// Someone who opens a shared design link (#design=…) may never have heard of Lunima. A small,
// dismissible note says where the design comes from and how to start one of their own; it never
// blocks the editor and leaves the shared copy untouched. Opened without a design, nothing shows.
(function () {
    "use strict";

    if (!/^#design=/.test(globalThis.location.hash)) return;

    // The app's five UI languages: the language chosen in the app's settings (kept in local
    // storage by BrowserPreferences) wins, else the browser's language, as on the app's first start.
    const texts = {
        en: ["Someone shared this photonic chip with you. Made with Lunima — free and open source.", "Start your own", "What is Lunima?", "Close", "About this shared design"],
        de: ["Jemand hat diesen photonischen Chip mit dir geteilt. Gemacht mit Lunima – kostenlos und Open Source.", "Eigenes Design starten", "Was ist Lunima?", "Schließen", "Über dieses geteilte Design"],
        es: ["Alguien ha compartido contigo este chip fotónico. Hecho con Lunima: gratuito y de código abierto.", "Empieza el tuyo", "¿Qué es Lunima?", "Cerrar", "Sobre este diseño compartido"],
        zh: ["有人与你分享了这个光子芯片。由 Lunima 制作——免费且开源。", "创建你自己的设计", "Lunima 是什么？", "关闭", "关于这个共享设计"],
        ja: ["このフォトニックチップが共有されました。Lunima で作成 — 無料のオープンソースです。", "自分で作ってみる", "Lunima とは？", "閉じる", "この共有デザインについて"],
    };

    function chosenLanguage() {
        try {
            const preferences = JSON.parse(globalThis.localStorage.getItem("lunima.user-preferences") || "{}");
            const language = preferences.UiLanguage || preferences.uiLanguage;
            if (typeof language === "string" && language !== "system") return language;
        } catch {
            // No or unreadable preferences: fall back to the browser's language.
        }
        return navigator.language || "en";
    }

    const language = chosenLanguage().slice(0, 2).toLowerCase();
    const [message, ownLabel, aboutLabel, closeLabel, regionLabel] = texts[language] || texts.en;

    function show() {
        const bar = document.createElement("aside");
        bar.className = "shared-banner";
        bar.setAttribute("role", "note");
        bar.setAttribute("aria-label", regionLabel);

        const text = document.createElement("span");
        text.textContent = message;

        const own = document.createElement("a");
        own.href = new URL("./", globalThis.location.href).pathname;
        own.target = "_blank";
        own.rel = "noopener";
        own.textContent = ownLabel;

        const about = document.createElement("a");
        about.href = new URL("../", globalThis.location.href).pathname;
        about.target = "_blank";
        about.rel = "noopener";
        about.textContent = aboutLabel;

        const close = document.createElement("button");
        close.type = "button";
        close.setAttribute("aria-label", closeLabel);
        close.textContent = "×";
        close.addEventListener("click", () => bar.remove());

        bar.append(text, own, about, close);
        document.body.append(bar);
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", show, { once: true });
    else show();
})();
