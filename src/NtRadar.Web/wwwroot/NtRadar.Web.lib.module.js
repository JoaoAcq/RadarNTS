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

export function afterWebStarted(blazor) {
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
