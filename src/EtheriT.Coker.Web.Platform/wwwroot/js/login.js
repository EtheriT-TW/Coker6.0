(() => {
    const form = document.getElementById("login-form");
    const password = document.getElementById("Password");
    const toggle = document.getElementById("toggle-password");
    const submit = document.getElementById("login-submit");

    toggle.addEventListener("click", () => {
        const visible = password.type === "password";
        password.type = visible ? "text" : "password";
        toggle.textContent = visible ? "隱藏" : "顯示";
        toggle.setAttribute("aria-pressed", String(visible));
        toggle.setAttribute("aria-label", visible ? "隱藏密碼" : "顯示密碼");
    });

    form.addEventListener("submit", () => {
        submit.disabled = true;
        submit.textContent = "登入中…";
    });

    // 從上一頁快取返回時，按鈕不能停在「登入中」。
    window.addEventListener("pageshow", () => {
        submit.disabled = false;
        submit.textContent = "登入";
    });
})();
