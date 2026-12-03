window.vaultMeetupMap = (() => {
    const CARTO_API_KEY = "cb1_5hgt_1_70ba447598d4d5696e0a3c7e";
    const maps = {};
    let lastGeocodeAt = 0;

    function createGoldIcon() {
        return window.L.divIcon({
            className: "vault-pin-wrapper",
            html: `<div class="vault-pin-ring"><div class="vault-pin-pulse"></div><div class="vault-pin-dot"></div></div>`,
            iconSize: [34, 34],
            iconAnchor: [17, 17],
            popupAnchor: [0, -16]
        });
    }

    function createPoiIcon(name) {
        const safeName = String(name || "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;");

        return window.L.divIcon({
            className: "vault-poi-wrapper",
            html: `<div class="vault-poi-marker">• ${safeName}</div>`,
            iconSize: [0, 0],
            iconAnchor: [0, 0]
        });
    }

    async function reverseGeocode(lat, lng) {
        const now = Date.now();
        if (now - lastGeocodeAt < 900) {
            return "";
        }
        lastGeocodeAt = now;

        try {
            const url = `https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}`;
            const resp = await fetch(url, { headers: { "Accept": "application/json" } });
            if (!resp.ok) return "";
            const data = await resp.json();
            if (!data) return "";

            const addr = data.address || {};
            const primary = data.name || addr.amenity || addr.shop || addr.mall || addr.building || addr.road || "";
            const area = addr.suburb || addr.neighbourhood || addr.city || addr.town || "";
            if (primary && area && !primary.includes(area)) {
                return `${primary}, ${area}`;
            }
            return data.display_name || "";
        } catch {
            return "";
        }
    }

    async function searchPlaces(query, biasLat, biasLng) {
        const q = (query || "").trim();
        if (q.length < 2) return [];

        const lat = typeof biasLat === "number" && !Number.isNaN(biasLat) ? biasLat : 14.5498;
        const lng = typeof biasLng === "number" && !Number.isNaN(biasLng) ? biasLng : 121.0558;

        try {
            const url = `https://photon.komoot.io/api/?q=${encodeURIComponent(q)}&lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}&limit=6`;
            const resp = await fetch(url, { headers: { "Accept": "application/json" } });
            if (!resp.ok) return [];
            const json = await resp.json();
            const features = Array.isArray(json.features) ? json.features : [];

            return features.map(f => {
                const coords = (f.geometry && f.geometry.coordinates) || [0, 0];
                const p = f.properties || {};
                const title = p.name || p.street || "Pinned Location";
                const subParts = [p.street, p.district, p.city, p.country].filter(Boolean);
                const subtitle = subParts.join(", ");
                return {
                    title: title,
                    subtitle: subtitle,
                    fullLabel: subtitle && !subtitle.startsWith(title) ? `${title}, ${subtitle}` : (subtitle || title),
                    lat: Number(coords[1]),
                    lng: Number(coords[0])
                };
            });
        } catch {
            return [];
        }
    }

    async function loadNearbyLandmarks(entry) {
        if (!entry || !entry.map || !entry.poiLayer) return;

        try {
            if (entry.map.getZoom() < 15) {
                entry.poiLayer.clearLayers();
                return;
            }

            const b = entry.map.getBounds();
            const bbox = `${b.getSouth().toFixed(5)},${b.getWest().toFixed(5)},${b.getNorth().toFixed(5)},${b.getEast().toFixed(5)}`;
            const query = `
                [out:json][timeout:10];
                (
                  node["name"]["amenity"~"cafe|restaurant|fast_food|bank|atm|pharmacy|post_office|police|hospital|school|place_of_worship"](${bbox});
                  node["name"]["shop"~"mall|supermarket|convenience|electronics|hobby|toys|clothes|books"](${bbox});
                  node["name"]["tourism"~"hotel|attraction|museum|artwork"](${bbox});
                  node["name"]["leisure"~"park|fitness_centre|stadium"](${bbox});
                  node["name"]["railway"="station"](${bbox});
                );
                out body 45;
            `;

            const resp = await fetch("https://overpass-api.de/api/interpreter", {
                method: "POST",
                headers: { "Content-Type": "application/x-www-form-urlencoded;charset=UTF-8" },
                body: `data=${encodeURIComponent(query)}`
            });
            if (!resp.ok) return;

            const data = await resp.json();
            const elements = Array.isArray(data.elements) ? data.elements : [];

            entry.poiLayer.clearLayers();

            for (const el of elements) {
                const name = el.tags && el.tags.name;
                if (!name || typeof el.lat !== "number" || typeof el.lon !== "number") continue;

                const poiMarker = window.L.marker([el.lat, el.lon], {
                    icon: createPoiIcon(name),
                    interactive: true
                });

                poiMarker.on("click", async (ev) => {
                    window.L.DomEvent.stopPropagation(ev);
                    entry.marker.setLatLng([el.lat, el.lon]);
                    entry.marker.bindPopup(`<strong style='color:#E2B857;'>${name}</strong><br/>Selected as meetup spot`).openPopup();
                    if (entry.dotNetRef) {
                        try {
                            await entry.dotNetRef.invokeMethodAsync("OnPinChanged", el.lat, el.lon, name);
                        } catch { }
                    }
                });

                poiMarker.addTo(entry.poiLayer);
            }
        } catch {
            // Keep existing POIs if Overpass times out or is rate-limited
        }
    }

    function init(elementId, lat, lng, darkTheme, dotNetRef) {
        destroy(elementId);

        const el = document.getElementById(elementId);
        if (!el) {
            throw new Error(`Map container #${elementId} was not found in DOM.`);
        }

        if (typeof window.L === "undefined") {
            throw new Error("Leaflet failed to load. Check internet connection.");
        }

        const startLat = typeof lat === "number" && !Number.isNaN(lat) ? lat : 14.5498;
        const startLng = typeof lng === "number" && !Number.isNaN(lng) ? lng : 121.0558;

        const map = window.L.map(elementId, {
            tap: true,
            zoomControl: true,
            boxZoom: false,
            keyboard: false
        }).setView([startLat, startLng], 16);

        const keyQuery = encodeURIComponent(CARTO_API_KEY);
        const darkLayer = window.L.tileLayer(
            `https://basemaps.cartocdn.com/rastertiles/dark_all/{z}/{x}/{y}.png?key=${keyQuery}`,
            {
                maxZoom: 19,
                attribution: "&copy; OpenStreetMap &copy; CARTO &copy; Overpass"
            }
        );

        const streetLayer = window.L.tileLayer(
            `https://basemaps.cartocdn.com/rastertiles/voyager/{z}/{x}/{y}.png?key=${keyQuery}`,
            {
                maxZoom: 19,
                attribution: "&copy; OpenStreetMap &copy; CARTO &copy; Overpass"
            }
        );

        const activeLayer = darkTheme !== false ? darkLayer : streetLayer;
        activeLayer.addTo(map);

        const poiLayer = window.L.layerGroup().addTo(map);

        const marker = window.L.marker([startLat, startLng], {
            draggable: true,
            icon: createGoldIcon()
        }).addTo(map);

        marker.bindPopup("<strong style='color:#E2B857;'>Meetup Spot</strong><br/>Tap a landmark, drag pin, or tap map");

        async function notify(newLat, newLng) {
            const label = await reverseGeocode(newLat, newLng);
            if (dotNetRef) {
                try {
                    await dotNetRef.invokeMethodAsync("OnPinChanged", newLat, newLng, label);
                } catch { }
            }
        }

        map.on("click", async (e) => {
            marker.setLatLng(e.latlng);
            await notify(e.latlng.lat, e.latlng.lng);
        });

        marker.on("dragend", async () => {
            const pos = marker.getLatLng();
            await notify(pos.lat, pos.lng);
        });

        const entry = { map, marker, poiLayer, darkLayer, streetLayer, dotNetRef, moveTimer: null };
        maps[elementId] = entry;

        map.on("moveend", () => {
            clearTimeout(entry.moveTimer);
            entry.moveTimer = setTimeout(() => {
                if (maps[elementId]) {
                    loadNearbyLandmarks(maps[elementId]);
                }
            }, 350);
        });

        setTimeout(() => {
            if (maps[elementId]) {
                try {
                    maps[elementId].map.invalidateSize();
                    loadNearbyLandmarks(maps[elementId]);
                } catch { }
            }
        }, 150);

        setTimeout(() => {
            if (maps[elementId]) {
                try {
                    maps[elementId].map.invalidateSize();
                } catch { }
            }
        }, 350);

        return true;
    }

    function setTheme(elementId, darkTheme) {
        const entry = maps[elementId];
        if (!entry) return false;
        try {
            if (darkTheme) {
                if (entry.map.hasLayer(entry.streetLayer)) entry.map.removeLayer(entry.streetLayer);
                if (!entry.map.hasLayer(entry.darkLayer)) entry.darkLayer.addTo(entry.map);
            } else {
                if (entry.map.hasLayer(entry.darkLayer)) entry.map.removeLayer(entry.darkLayer);
                if (!entry.map.hasLayer(entry.streetLayer)) entry.streetLayer.addTo(entry.map);
            }
            return true;
        } catch {
            return false;
        }
    }

    function movePin(elementId, lat, lng, label) {
        const entry = maps[elementId];
        if (!entry) return false;
        try {
            entry.marker.setLatLng([lat, lng]);
            entry.map.flyTo([lat, lng], 16, { duration: 0.6 });
            if (label) {
                entry.marker.setPopupContent(`<strong style='color:#E2B857;'>Meetup Spot</strong><br/>${label}`).openPopup();
            }
            entry.map.invalidateSize();
            return true;
        } catch {
            return false;
        }
    }

    function destroy(elementId) {
        const entry = maps[elementId];
        if (!entry) return;
        clearTimeout(entry.moveTimer);
        entry.dotNetRef = null;
        try {
            entry.map.remove();
        } catch { }
        delete maps[elementId];
    }

    return { init, setTheme, movePin, searchPlaces, destroy };
})();