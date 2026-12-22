// Mapa de nuvens da aba Tempo (Leaflet 1.9.4, cópia local em lib/leaflet).
// Camadas, de baixo para cima (todas NASA GIBS, públicas e sem chave): fundo Blue Marble (claro) ou Black Marble
// (escuro) → nuvens GOES-East GeoColor → fronteiras/litoral e nomes → marcador da estação com os valores reais dos sensores. Tema claro/escuro segue o sistema operacional.
// A configuração vem de GET /api/weather/map (o front nunca monta URLs de terceiros por conta própria).

let leafletReady;

function loadLeaflet() {
    if (window.L) return Promise.resolve();
    leafletReady ??= new Promise((resolve, reject) => {
        const css = document.createElement("link");
        css.rel = "stylesheet";
        css.href = "lib/leaflet/leaflet.css";
        document.head.appendChild(css);
        const js = document.createElement("script");
        js.src = "lib/leaflet/leaflet.js";
        js.onload = () => resolve();
        js.onerror = () => { leafletReady = undefined; reject(new Error("Falha ao carregar o Leaflet")); };
        document.head.appendChild(js);
    });
    return leafletReady;
}

const dark = window.matchMedia("(prefers-color-scheme: dark)");

function tileLayer(layer, extra = {}) {
    return L.tileLayer(layer.urlTemplate, {
        attribution: layer.attribution,
        maxNativeZoom: layer.maxNativeZoom,
        maxZoom: layer.maxZoom,
        ...extra
    });
}

/** Cria o mapa; devolve um objeto com os métodos usados pelo componente Blazor. */
export async function create(element, config) {
    await loadLeaflet();

    const map = L.map(element, {
        center: [config.latitude, config.longitude],
        zoom: config.zoom,
        minZoom: 3,
        maxZoom: 10,
        zoomSnap: 0.5,
        attributionControl: true
    });
    map.attributionControl.setPrefix('<a href="https://leafletjs.com">Leaflet</a>');

    // Painéis: nuvens entre a base (200) e os rótulos; rótulos acima das nuvens e sem capturar o mouse
    map.createPane("clouds").style.zIndex = 350;
    map.createPane("labels").style.zIndex = 450;
    map.getPane("labels").style.pointerEvents = "none";

    let base;
    function applyTheme() {
        base?.remove();
        base = tileLayer(dark.matches ? config.baseDark : config.baseLight).addTo(map);
    }
    applyTheme();
    for (const overlay of config.overlays) tileLayer(overlay, { pane: "labels" }).addTo(map);
    dark.addEventListener("change", applyTheme);

    // Nuvens com troca em buffer duplo: o quadro novo só substitui o anterior depois de carregar (sem piscar)
    const cloudOptions = {
        pane: "clouds",
        opacity: 0,
        maxNativeZoom: config.satellite.maxNativeZoom,
        maxZoom: config.satellite.maxZoom,
        attribution: config.satellite.attribution,
        bounds: [[-85, -180], [85, 180]]
    };
    let shown = null, pending = null;
    const cloudOpacity = 0.85;

    function showFrame(iso) {
        const url = iso ? config.satellite.urlTemplate.replace("{time}", iso) : config.satelliteLatestUrl;
        if (shown?._url === url) return;
        if (pending) { pending.remove(); pending = null; }
        const layer = L.tileLayer(url, cloudOptions);
        pending = layer;
        layer.once("load", () => {
            if (pending !== layer) return;
            layer.setOpacity(cloudOpacity);
            shown?.remove();
            shown = layer;
            pending = null;
        });
        layer.addTo(map);
    }

    // Estação: rótulo com os valores reais (texto puro — nada de HTML vindo de fora)
    const label = document.createElement("div");
    label.className = "wxmap__station";
    const title = document.createElement("strong");
    const values = document.createElement("span");
    label.append(title, values);
    title.textContent = config.locationName;
    const marker = L.marker([config.latitude, config.longitude], {
        icon: L.divIcon({ className: "wxmap__marker", html: label, iconSize: null, iconAnchor: [7, 7] }),
        keyboard: false,
        title: config.locationName
    }).addTo(map);

    // O contêiner muda de tamanho com o grid responsivo
    const resize = new ResizeObserver(() => map.invalidateSize());
    resize.observe(element);

    return {
        showFrame,
        setStation(text) { values.textContent = text; },
        recenter() { map.setView([config.latitude, config.longitude], config.zoom); },
        dispose() {
            resize.disconnect();
            dark.removeEventListener("change", applyTheme);
            marker.remove();
            map.remove();
        }
    };
}
