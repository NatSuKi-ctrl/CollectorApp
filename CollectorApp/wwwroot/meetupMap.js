window.vaultMeetupMap = (() => {
    const maps = {};
    let lastGeocodeAt = 0;

    async function reverseGeocode(lat, lng) {
        const now = Date.now();
        if (now - lastGeocodeAt < 1100) {
            return "";
        }
        lastGeocodeAt = now;

        try {
            const url = `https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat=${encodeURIComponent(lat)}&lon=${encodeURIComponent(lng)}`;
            const resp = await fetch(url, {
                headers: { "Accept": "application/json" }
            });
            if (!resp.ok) return "";
            const data = await resp.json();
            return data.display_name || "";
        } catch {
            return "";
        }
    }

    function init(elementId, lat, lng, dotNetRef) {
        destroy(elementId);

        const el = document.getElementById(elementId);
        if (!el) {
            throw new Error(`Map container #${elementId} was not found in DOM.`);
        }

        if (typeof window.L === "undefined") {
            throw new Error("Leaflet (window.L) is not loaded. Check internet access or index.html script tag.");
        }

        const startLat = typeof lat === "number" && !Number.isNaN(lat) ? lat : 14.5498;
        const startLng = typeof lng === "number" && !Number.isNaN(lng) ? lng : 121.0509;

        const map = window.L.map(elementId, {
            tap: true,
            zoomControl: true
        }).setView([startLat, startLng], 15);

        const cartoLayer = window.L.tileLayer("https://{s}.basemaps.cartocdn.com/rastertiles/voyager/{z}/{x}/{y}{r}.png", {
            maxZoom: 19,
            attribution: "&copy; OpenStreetMap &copy; CARTO"
        });

        const osmLayer = window.L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19,
            attribution: "&copy; OpenStreetMap"
        });

        let cartoErrors = 0;
        cartoLayer.on("tileerror", () => {
            cartoErrors += 1;
            if (cartoErrors >= 3 && !map.hasLayer(osmLayer)) {
                map.removeLayer(cartoLayer);
                osmLayer.addTo(map);
            }
        });

        cartoLayer.addTo(map);

        const marker = window.L.marker([startLat, startLng], { draggable: true }).addTo(map);
        marker.bindPopup("Meetup Spot (drag or click map to move)").openPopup();

        async function notify(newLat, newLng) {
            const label = await reverseGeocode(newLat, newLng);
            if (dotNetRef) {
                try {
                    await dotNetRef.invokeMethodAsync("OnPinChanged", newLat, newLng, label);
                } catch {
                    // Ignore if component was disposed
                }
            }
        }

        map.on("click", async (e) => {
            marker.setLatLng(e.latlng);
            marker.setPopupContent(`Pinned: ${e.latlng.lat.toFixed(5)}, ${e.latlng.lng.toFixed(5)}`).openPopup();
            await notify(e.latlng.lat, e.latlng.lng);
        });

        marker.on("dragend", async () => {
            const pos = marker.getLatLng();
            marker.setPopupContent(`Pinned: ${pos.lat.toFixed(5)}, ${pos.lng.toFixed(5)}`).openPopup();
            await notify(pos.lat, pos.lng);
        });

        maps[elementId] = { map, marker };

        setTimeout(() => {
            if (maps[elementId]) maps[elementId].map.invalidateSize();
        }, 120);

        setTimeout(() => {
            if (maps[elementId]) maps[elementId].map.invalidateSize();
        }, 350);

        return true;
    }

    function movePin(elementId, lat, lng) {
        const entry = maps[elementId];
        if (!entry) return false;
        entry.marker.setLatLng([lat, lng]);
        entry.map.setView([lat, lng], 16);
        entry.map.invalidateSize();
        return true;
    }

    function destroy(elementId) {
        const entry = maps[elementId];
        if (!entry) return;
        try {
            entry.map.remove();
        } catch {
            // Ignore cleanup errors
        }
        delete maps[elementId];
    }

    return { init, movePin, destroy };
})();