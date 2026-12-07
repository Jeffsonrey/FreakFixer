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
