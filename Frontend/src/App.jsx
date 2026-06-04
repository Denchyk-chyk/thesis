const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5255';

export default function App() {
  return (
    <main className="app-shell">
      <section className="intro">
        <p className="eyebrow">Big Data Flexible Visualizer</p>
        <h1>BDFleVi</h1>
        <p>
          Стартовий React workspace готовий до підключення upload flow,
          preprocessing controls та Apache ECharts dashboard.
        </p>
      </section>

      <section className="status-panel" aria-label="Project status">
        <div>
          <span>Backend API</span>
          <strong>{apiBaseUrl}</strong>
        </div>
        <div>
          <span>Visualization engine</span>
          <strong>Apache ECharts</strong>
        </div>
      </section>
    </main>
  );
}
