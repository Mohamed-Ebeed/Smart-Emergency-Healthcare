(() => {
    "use strict";

    const config = window.operatorTrackingConfig || {};
    const listElement = document.getElementById("ambulance-list");
    const countElement = document.getElementById("ambulance-count");
    const connectionElement = document.getElementById("tracking-connection");
    const refreshButton = document.getElementById("tracking-refresh");

    if (!listElement || !countElement || !connectionElement || !refreshButton) return;

    const ambulances = new Map();
    const markers = new Map();
    let map = null;

    const statusColor = (status) => {
        const value = String(status || "").toLowerCase();
        if (value === "available") return "#198754";
        if (value === "busy") return "#ffc107";
        return "#6c757d";
    };

    const hasCoordinates = (item) =>
        Number.isFinite(Number(item.latitude)) &&
        Number.isFinite(Number(item.longitude)) &&
        item.latitude !== null && item.longitude !== null;

    function setConnection(text, style) {
        connectionElement.textContent = text;
        connectionElement.className = "badge " + style;
    }

    function createMarker(item) {
        const color = statusColor(item.status);
        const icon = L.divIcon({
            className: "ambulance-map-marker",
            html: '<div style="background:' + color + ';width:18px;height:18px;border:3px solid white;border-radius:50%;box-shadow:0 1px 5px #555;"></div>',
            iconSize: [18, 18],
            iconAnchor: [9, 9]
        });
        return L.marker([Number(item.latitude), Number(item.longitude)], { icon })
            .bindPopup("");
    }

    function updateMapMarker(item) {
        if (!map || !item || !item.ambulanceId) return;

        const existing = markers.get(item.ambulanceId);
        if (!hasCoordinates(item)) {
            if (existing) {
                map.removeLayer(existing);
                markers.delete(item.ambulanceId);
            }
            return;
        }

        const popupText = document.createElement("div");
        const vehicle = document.createElement("strong");
        vehicle.textContent = item.vehicleNumber || ("Ambulance #" + item.ambulanceId);
        const details = document.createElement("div");
        details.textContent = (item.hospitalName || "Hospital") + " · " + (item.status || "Unknown");
        popupText.append(vehicle, details);

        if (existing) {
            existing.setLatLng([Number(item.latitude), Number(item.longitude)]);
            existing.setIcon(createMarker(item).options.icon);
            existing.setPopupContent(popupText);
        } else {
            const marker = createMarker(item).addTo(map);
            marker.setPopupContent(popupText);
            markers.set(item.ambulanceId, marker);
        }
    }

    function renderList() {
        listElement.replaceChildren();
        const items = Array.from(ambulances.values())
            .sort((a, b) => String(a.vehicleNumber).localeCompare(String(b.vehicleNumber)));

        countElement.textContent = String(items.length);

        if (!items.length) {
            const empty = document.createElement("p");
            empty.className = "small text-muted mb-0";
            empty.textContent = "No ambulances were returned by the API.";
            listElement.appendChild(empty);
            return;
        }

        for (const item of items) {
            const card = document.createElement("div");
            card.className = "border rounded-3 p-3";

            const top = document.createElement("div");
            top.className = "d-flex justify-content-between align-items-start gap-2";

            const vehicle = document.createElement("strong");
            vehicle.className = "text-break";
            vehicle.textContent = item.vehicleNumber || ("Ambulance #" + item.ambulanceId);

            const status = document.createElement("span");
            status.className = "badge " + (
                String(item.status).toLowerCase() === "available" ? "text-bg-success" :
                String(item.status).toLowerCase() === "busy" ? "text-bg-warning" : "text-bg-secondary"
            );
            status.textContent = item.status || "Unknown";
            top.append(vehicle, status);

            const hospital = document.createElement("div");
            hospital.className = "small text-muted mt-2";
            hospital.textContent = item.hospitalName || "Hospital #" + item.hospitalId;

            const location = document.createElement("div");
            location.className = "small text-muted";
            location.textContent = hasCoordinates(item)
                ? Number(item.latitude).toFixed(5) + ", " + Number(item.longitude).toFixed(5)
                : "GPS location not available yet";

            card.append(top, hospital, location);
            listElement.appendChild(card);
        }
    }

    function upsertAmbulance(item) {
        if (!item || !item.ambulanceId) return;
        const current = ambulances.get(item.ambulanceId) || {};
        const updated = { ...current, ...item };
        ambulances.set(item.ambulanceId, updated);
        updateMapMarker(updated);
        renderList();
    }

    function initializeMap() {
        if (!window.L) {
            setConnection("Map library unavailable", "text-bg-danger");
            return;
        }

        map = L.map("ambulance-map").setView([31.0409, 31.3785], 7);
        L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
            maxZoom: 19,
            attribution: "&copy; OpenStreetMap contributors"
        }).addTo(map);

        for (const item of ambulances.values()) updateMapMarker(item);

        const located = Array.from(ambulances.values()).filter(hasCoordinates);
        if (located.length === 1) {
            map.setView([Number(located[0].latitude), Number(located[0].longitude)], 13);
        } else if (located.length > 1) {
            const bounds = L.latLngBounds(located.map(item => [
                Number(item.latitude), Number(item.longitude)
            ]));
            map.fitBounds(bounds, { padding: [30, 30], maxZoom: 13 });
        }
    }

    for (const item of (config.initialAmbulances || [])) {
        if (item && item.ambulanceId) ambulances.set(item.ambulanceId, item);
    }

    renderList();
    initializeMap();

    refreshButton.addEventListener("click", () => window.location.reload());

    if (!window.signalR || !config.hubUrl || !config.accessToken) {
        setConnection("Live updates unavailable", "text-bg-warning");
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl(config.hubUrl, {
            accessTokenFactory: () => config.accessToken
        })
        .withAutomaticReconnect()
        .build();

    connection.on("AmbulanceChanged", (event) => {
        if (!event || !event.ambulanceId) return;

        const previous = ambulances.get(event.ambulanceId) || {};
        upsertAmbulance({
            ...previous,
            ambulanceId: event.ambulanceId,
            hospitalId: event.hospitalId ?? previous.hospitalId,
            status: event.status ?? previous.status,
            latitude: event.latitude ?? previous.latitude,
            longitude: event.longitude ?? previous.longitude
        });
    });

    connection.onreconnecting(() => setConnection("Reconnecting…", "text-bg-warning"));
    connection.onreconnected(() => setConnection("Live", "text-bg-success"));
    connection.onclose(() => setConnection("Disconnected", "text-bg-danger"));

    connection.start()
        .then(() => setConnection("Live", "text-bg-success"))
        .catch(() => setConnection("Live connection failed", "text-bg-danger"));
})();
