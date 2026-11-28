let scrollHandler = null;
let resizeHandler = null;
let currentDotNetRef = null;
let trackedSections = [];
let lastLabel = null;
let mutationObserver = null;
let lastScrolledLootAnchor = null;

// The Loot page only renders #loot-unique when the selected monster variant
// actually defines unique rewards.  Keep the matching sidebar Index entry in
// sync, including after changing variants or Ledger/Compendium appearance.
function syncOptionalLootIndex() {
    const hasUniqueLoot = document.getElementById("loot-unique") !== null;
    for (const link of document.querySelectorAll(".side-nav a.index-link")) {
        const href = link.getAttribute("href") || "";
        if (href.endsWith("#loot-unique")) {
            link.style.display = hasUniqueLoot ? "" : "none";
        }
    }
}

function updateActiveSection() {
    syncOptionalLootIndex();
    if (!currentDotNetRef || trackedSections.length === 0) {
        return;
    }

    // Slightly below the fixed mobile bar.
    const threshold = 76;

    let active = null;
    const visibleSections = [];

    for (const item of trackedSections) {
        // Blazor can replace section elements when the appearance changes.
        const element = document.getElementById(item.id);
        if (!element) continue;
        visibleSections.push(item);

        const top = element.getBoundingClientRect().top;
        if (!active || top <= threshold) {
            active = item;
        } else {
            break;
        }
    }

    if (!active) return;

    // A direct link (or a link clicked while the async catalogue is loading)
    // needs its target to exist before the browser can scroll to it.
    const hash = decodeURIComponent(window.location.hash.slice(1));
    if (hash.startsWith("loot-")) {
        const scrollKey = window.location.pathname + window.location.search + window.location.hash;
        const target = document.getElementById(hash);
        if (target && scrollKey !== lastScrolledLootAnchor) {
            lastScrolledLootAnchor = scrollKey;
            target.scrollIntoView({ block: "start" });
        }
    }

    // At the very bottom of the page, make sure the final section can win.
    const nearBottom =
        window.innerHeight + window.scrollY >=
        document.documentElement.scrollHeight - 4;

    if (nearBottom) {
        active = visibleSections[visibleSections.length - 1];
    }

    if (active.label !== lastLabel) {
        lastLabel = active.label;

        currentDotNetRef
            .invokeMethodAsync("SetActiveIndexLabel", active.label)
            .catch(() => {
                // Circuit may have disconnected during navigation.
            });
    }
}

export function initializeSectionTracking(dotNetRef, items) {
    disposeSectionTracking();

    currentDotNetRef = dotNetRef;

    trackedSections = (items ?? []).map(item => ({
        id: item.id,
        label: item.label
    }));

    if (trackedSections.length === 0) {
        return;
    }

    scrollHandler = () => {
        window.requestAnimationFrame(updateActiveSection);
    };

    resizeHandler = () => {
        window.requestAnimationFrame(updateActiveSection);
    };

    window.addEventListener("scroll", scrollHandler, { passive: true });
    window.addEventListener("resize", resizeHandler, { passive: true });

    // Delayed async Razor content and appearance switching can add/replace IDs.
    mutationObserver = new MutationObserver(() => {
        window.requestAnimationFrame(updateActiveSection);
    });
    mutationObserver.observe(document.body, { childList: true, subtree: true });

    window.requestAnimationFrame(updateActiveSection);
}

export function disposeSectionTracking() {
    if (mutationObserver) {
        mutationObserver.disconnect();
        mutationObserver = null;
    }

    if (scrollHandler) {
        window.removeEventListener("scroll", scrollHandler);
    }

    if (resizeHandler) {
        window.removeEventListener("resize", resizeHandler);
    }

    scrollHandler = null;
    resizeHandler = null;
    currentDotNetRef = null;
    trackedSections = [];
    lastLabel = null;
}

