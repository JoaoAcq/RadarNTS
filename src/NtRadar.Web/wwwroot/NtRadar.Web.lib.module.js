// Inicializador JS do Blazor (carregado automaticamente pelo blazor.web.js). Só melhorias progressivas:
// tudo funciona sem ele (menus são <details>, tema é um formulário POST).
//  - reinicia a animação de entrada do <main> a cada navegação aprimorada para outra página;
//  - fecha menus abertos (<details data-menu>) ao navegar, com Esc e com clique fora.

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

export function afterWebStarted(blazor) {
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
