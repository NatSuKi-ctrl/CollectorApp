window.vaultCharts = window.vaultCharts || {};

window.vaultCharts.renderPriceHistory = function (canvasId, labels, marketValues, dropFlags) {
    const canvas = document.getElementById(canvasId);
    if (!canvas || typeof Chart === "undefined") return;

    if (window.vaultCharts[canvasId]) {
        window.vaultCharts[canvasId].destroy();
    }

    const pointColors = (dropFlags || []).map(isDrop => isDrop ? "#EF4444" : "#E2B857");

    window.vaultCharts[canvasId] = new Chart(canvas.getContext("2d"), {
        type: "line",
        data: {
            labels: labels,
            datasets: [{
                label: "Estimated Market Value ($)",
                data: marketValues,
                borderColor: "#E2B857",
                backgroundColor: "rgba(226, 184, 87, 0.12)",
                pointBackgroundColor: pointColors,
                pointBorderColor: pointColors,
                pointRadius: 4,
                pointHoverRadius: 6,
                borderWidth: 2,
                tension: 0.25,
                fill: true
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            plugins: {
                legend: {
                    labels: { color: "#94A3B8", font: { size: 11 } }
                }
            },
            scales: {
                x: {
                    ticks: { color: "#94A3B8", maxTicksLimit: 8 },
                    grid: { color: "rgba(45, 45, 52, 0.5)" }
                },
                y: {
                    ticks: {
                        color: "#94A3B8",
                        callback: val => "$" + Number(val).toFixed(2)
                    },
                    grid: { color: "rgba(45, 45, 52, 0.5)" }
                }
            }
        }
    });
};