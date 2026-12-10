// Someone who opens a shared design link (#design=…) may never have heard of Lunima. A small,
// dismissible note says where the design comes from and how to start one of their own; it never
// blocks the editor and leaves the shared copy untouched. Opened without a design, nothing shows.
(function () {
    "use strict";

    if (!/^#design=/.test(globalThis.location.hash)) return;

    // The app's five UI languages, picked from the browser's language like its first start.
    const texts = {
        en: ["Someone shared this photonic chip with you. Made with Lunima — free and open source.", "Start your own", "What is Lunima?", "Close"],
        de: ["Jemand hat diesen photonischen Chip mit dir geteilt. Gemacht mit Lunima – kostenlos und Open Source.", "Eigenes Design starten", "Was ist Lunima?", "Schließen"],
        es: ["Alguien ha compartido contigo este chip fotónico. Hecho con Lunima: gratuito y de código abierto.", "Empieza el tuyo", "¿Qué es Lunima?", "Cerrar"],
        zh: ["有人与你分享了这个光子芯片。由 Lunima 制作——免费且开源。", "创建你自己的设计", "Lunima 是什么？", "关闭"],
        ja: ["このフォトニックチップが共有されました。Lunima で作成 — 無料のオープンソースです。", "自分で作ってみる", "Lunima とは？", "閉じる"],
    };
    const language = (navigator.language || "en").slice(0, 2).toLowerCase();
    const [message, ownLabel, aboutLabel, closeLabel] = texts[language] || texts.en;

    function show() {
        const bar = document.createElement("aside");
        bar.className = "shared-banner";
        bar.setAttribute("role", "note");
        bar.setAttribute("aria-label", "About this shared design");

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
