// Inicializador JS do Blazor (carregado automaticamente pelo blazor.web.js). Só melhorias progressivas:
// tudo funciona sem ele (menus são <details>, tema é um formulário POST).
//  - reinicia a animação de entrada do <main> a cada navegação aprimorada para outra página;
//  - fecha menus abertos (<details data-menu>) ao navegar, com Esc e com clique fora;
//  - valida o cadastro enquanto a pessoa preenche (o servidor continua validando no envio).

const MENU_SELECTOR = "details[data-menu][open]";

function closeMenus(except) {
    for (const menu of document.querySelectorAll(MENU_SELECTOR)) {
        if (menu !== except) {
            menu.removeAttribute("open");
        }
    }
}

function replayPageEnter() {
    const main = document.getElementById("conteudo");
    if (!main) {
        return;
    }

    main.classList.remove("page-enter");
    void main.offsetWidth; // força o reflow para a animação recomeçar
    main.classList.add("page-enter");
}

// ---- Armadilha de foco dos diálogos ([data-focus-trap], ex.: MilestoneCorrectionDialog) ----
// O diálogo é montado/removido pelo Blazor, então um MutationObserver cuida do ciclo de vida:
// ao aparecer, guarda quem tinha o foco (o botão que abriu) e foca o primeiro campo; ao sumir, devolve o foco.
const TRAP_SELECTOR = "[data-focus-trap]";
const FOCUSABLE_SELECTOR =
    "a[href], button:not([disabled]), input:not([disabled]):not([type=hidden]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex='-1'])";

let trapOpener = null;
let trapActive = false;

function focusableIn(container) {
    return [...container.querySelectorAll(FOCUSABLE_SELECTOR)].filter((element) => element.offsetParent !== null);
}

function syncFocusTrap() {
    const trap = document.querySelector(TRAP_SELECTOR);

    if (trap && !trapActive) {
        trapActive = true;
        trapOpener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
        (focusableIn(trap)[0] ?? trap).focus();
    } else if (!trap && trapActive) {
        trapActive = false;
        if (trapOpener?.isConnected) {
            trapOpener.focus();
        }
        trapOpener = null;
    }
}

function trapTab(event) {
    const trap = document.querySelector(TRAP_SELECTOR);
    if (event.key !== "Tab" || !trap) {
        return;
    }

    // Outro <dialog> modal aberto (ex.: o de reconexão do Blazor) fora da armadilha: deixa o Tab com ele
    const otherModal = document.querySelector("dialog[open]");
    if (otherModal && !otherModal.contains(trap)) {
        return;
    }

    const items = focusableIn(trap);
    if (items.length === 0) {
        event.preventDefault();
        trap.focus();
        return;
    }

    const first = items[0];
    const last = items[items.length - 1];
    const inside = trap.contains(document.activeElement);

    if (!inside || (event.shiftKey && (document.activeElement === first || document.activeElement === trap))) {
        event.preventDefault();
        (event.shiftKey ? last : first).focus();
    } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
    }
}

// ---- Validação ao vivo do cadastro (Register.razor) ----
// Eventos delegados no document: funcionam também depois de uma navegação aprimorada, que troca o formulário.
// Os requisitos espelham as regras do Identity (8+ caracteres, maiúscula, minúscula e número).
const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PASSWORD_RULES = {
    length: (value) => value.length >= 8,
    upper: (value) => /\p{Lu}/u.test(value),
    lower: (value) => /\p{Ll}/u.test(value),
    digit: (value) => /[0-9]/.test(value),
};

function liveMessageFor(input) {
    return input.closest(".auth-field")?.querySelector("[data-live-message]") ?? null;
}

function setLiveMessage(input, text, ok = false) {
    const message = liveMessageFor(input);
    if (!message) {
        return;
    }

    message.textContent = text;
    message.classList.toggle("is-ok", ok && text !== "");
    if (text === "" || ok) {
        input.removeAttribute("aria-invalid");
    } else {
        input.setAttribute("aria-invalid", "true");
    }
}

// Ao mexer no campo, a mensagem que o servidor mandou no último envio deixa de valer
function hideServerMessages(input) {
    for (const message of input.closest(".auth-field")?.querySelectorAll(".validation-message:not([data-live-message])") ?? []) {
        message.hidden = true;
    }
    input.classList.remove("invalid");
}

function validateEmail(input) {
    const value = input.value.trim();
    if (value === "") {
        setLiveMessage(input, input.dataset.touched ? "Informe o e-mail." : "");
    } else {
        setLiveMessage(input, EMAIL_PATTERN.test(value) ? "" : "Informe um e-mail válido.");
    }
}

function updatePasswordRules(input) {
    const list = document.getElementById(input.dataset.passwordRules);
    for (const item of list?.querySelectorAll("[data-rule]") ?? []) {
        const met = PASSWORD_RULES[item.dataset.rule]?.(input.value) ?? false;
        item.classList.toggle("is-met", met);
    }
}

function checkConfirmation(confirm) {
    const password = document.getElementById(confirm.dataset.confirmFor);
    if (!password || confirm.value === "") {
        setLiveMessage(confirm, "");
    } else if (confirm.value === password.value) {
        setLiveMessage(confirm, "As senhas conferem.", true);
    } else if (password.value.startsWith(confirm.value)) {
        // Ainda digitando e, até aqui, igual: sem aviso
        setLiveMessage(confirm, "");
    } else {
        setLiveMessage(confirm, "As senhas não conferem.");
    }
}

function onFormInput(event) {
    const input = event.target;
    if (!(input instanceof HTMLInputElement)) {
        return;
    }

    if (input.matches("[data-validate-email], [data-password-rules], [data-confirm-for]")) {
        hideServerMessages(input);
    }

    if (input.matches("[data-validate-email]")) {
        input.dataset.touched = "true";
        // Só revalida enquanto digita se já há erro na tela (o aviso some assim que o e-mail fica válido)
        if (input.getAttribute("aria-invalid") === "true") {
            validateEmail(input);
        }
    }

    if (input.matches("[data-password-rules]")) {
        updatePasswordRules(input);
        const confirm = document.querySelector(`[data-confirm-for="${input.id}"]`);
        if (confirm instanceof HTMLInputElement) {
            checkConfirmation(confirm);
        }
    }

    if (input.matches("[data-confirm-for]")) {
        checkConfirmation(input);
    }
}

function onFormFocusOut(event) {
    if (event.target instanceof HTMLInputElement && event.target.matches("[data-validate-email]")) {
        validateEmail(event.target);
    }
}

export function afterWebStarted(blazor) {
    document.addEventListener("input", onFormInput);
    document.addEventListener("focusout", onFormFocusOut);

    new MutationObserver(syncFocusTrap).observe(document.body, { childList: true, subtree: true });
    document.addEventListener("keydown", trapTab);

    let lastPath = location.pathname;

    blazor.addEventListener("enhancedload", () => {
        closeMenus();
        if (location.pathname !== lastPath) {
            lastPath = location.pathname;
            replayPageEnter();
        }
    });

    document.addEventListener("click", (event) => {
        const target = event.target instanceof Element ? event.target.closest("details[data-menu]") : null;
        closeMenus(target);
    });

    document.addEventListener("keydown", (event) => {
        if (event.key !== "Escape") {
            return;
        }

        const open = document.querySelector(MENU_SELECTOR);
        if (open) {
            open.removeAttribute("open");
            open.querySelector("summary")?.focus();
        }
    });
}
