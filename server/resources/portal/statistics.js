import { Chart, BarController, BarElement, CategoryScale, LinearScale, Legend, Tooltip } from 'chart.js';

Chart.register(BarController, BarElement, CategoryScale, LinearScale, Legend, Tooltip);
const colors = ['#42bfc1', '#ee785c', '#9cabb9'];
for (const canvas of document.querySelectorAll('canvas[data-chart]')) {
    const table = document.getElementById(canvas.dataset.chart);
    const rows = [...table.tBodies[0].rows];
    if (!rows.length) continue;
    const isDelivery = canvas.dataset.chart === 'delivery';
    const labels = rows.map(row => row.cells[0].textContent);
    const datasets = [...table.tHead.rows[0].cells].slice(1).map((cell, index) => ({
        label: cell.textContent,
        data: rows.map(row => Number(row.cells[index + 1].textContent)),
        backgroundColor: colors[index],
        borderColor: '#14212b',
        borderWidth: 1,
    }));
    new Chart(canvas, {
        type: 'bar',
        data: {labels, datasets},
        options: {
            indexAxis: isDelivery ? 'y' : 'x',
            maintainAspectRatio: false,
            animation: false,
            color: '#e6e9e5',
            plugins: {legend: {labels: {color: '#e6e9e5'}}},
            scales: {
                x: {stacked: !isDelivery, ticks: {color: '#a8bdc5'}, grid: {color: '#4a626f'}},
                y: {stacked: !isDelivery, ticks: {color: '#a8bdc5'}, grid: {color: '#4a626f'}},
            },
        },
    });
}
