// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Show/hide toggle for password fields: a button with data-password-toggle
// switches the password input in the same input group between hidden and visible.
document.addEventListener("click", event => {
    const button = event.target.closest("[data-password-toggle]");
    if (!button) return;
    const input = button.closest(".input-group")?.querySelector("input");
    if (!input) return;
    const show = input.type === "password";
    input.type = show ? "text" : "password";
    button.textContent = show ? "Hide" : "Show";
    button.setAttribute("aria-label", show ? "Hide password" : "Show password");
    button.setAttribute("aria-pressed", String(show));
    // Return focus to the field so typing continues and Enter submits the form
    // (otherwise Enter would press this button again instead of signing in).
    input.focus();
    input.setSelectionRange(input.value.length, input.value.length);
});

// Catalog filters: results update as you type or pick a filter, without reloading the page.
// The page itself is fetched (same server-side search), so this works the same as pressing Search.
const liveFilter = document.querySelector("[data-live-filter]");
if (liveFilter) {
    let timer, latest = 0;
    const refresh = async () => {
        const params = new URLSearchParams();
        for (const [key, value] of new FormData(liveFilter)) if (String(value).trim() !== "") params.append(key, value);
        const url = liveFilter.getAttribute("action").split("#")[0] + (params.size ? "?" + params : "");
        const request = ++latest;
        const response = await fetch(url, { headers: { "X-Requested-With": "fetch" } });
        if (request !== latest || !response.ok) return;   // a newer search already started
        const page = new DOMParser().parseFromString(await response.text(), "text/html");
        document.getElementById("catalog-results").replaceWith(page.getElementById("catalog-results"));
        history.replaceState(null, "", url + "#services");
    };
    liveFilter.addEventListener("input", event => {
        clearTimeout(timer);
        timer = setTimeout(refresh, event.target.tagName === "SELECT" ? 0 : 300);
    });
    liveFilter.addEventListener("submit", event => { event.preventDefault(); clearTimeout(timer); refresh(); });
}
