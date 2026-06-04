import { useEffect, useMemo, useRef, useState } from 'react';
import * as echarts from 'echarts';

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5255';

const datasets = [
  { id: 'customer-2026', name: 'customer_data_2026.csv', size: '2.4 MB', date: 'May 18, 2026', status: 'Ready', badge: 'success' },
  { id: 'sales-metrics', name: 'sales_metrics.json', size: '1.8 MB', date: 'May 19, 2026', status: 'Processing', badge: 'primary' },
  { id: 'inventory-report', name: 'inventory_report.csv', size: '5.2 MB', date: 'May 20, 2026', status: 'Queued', badge: 'warning' },
  { id: 'user-analytics', name: 'user_analytics_q1.json', size: '3.1 MB', date: 'May 15, 2026', status: 'Ready', badge: 'success' },
  { id: 'financial-summary', name: 'financial_summary.csv', size: '876 KB', date: 'May 12, 2026', status: 'Ready', badge: 'success' },
];

const chartRows = [
  ['2026-05-01', 58, 51],
  ['2026-05-02', 82, 74],
  ['2026-05-03', 134, 136],
  ['2026-05-04', 94, 94],
  ['2026-05-05', 128, 130],
  ['2026-05-06', 106, 106],
  ['2026-05-07', 102, 103],
  ['2026-05-08', 64, 67],
  ['2026-05-09', 56, 58],
  ['2026-05-10', 92, 91],
  ['2026-05-11', 135, 136],
  ['2026-05-12', 82, 83],
  ['2026-05-13', 54, 51],
  ['2026-05-14', 107, 108],
  ['2026-05-15', 134, 136],
  ['2026-05-16', 112, 113],
  ['2026-05-17', 55, 54],
  ['2026-05-18', 126, 127],
  ['2026-05-19', 127, 128],
  ['2026-05-20', 92, 92],
];

const navItems = [
  { id: 'datasets', label: 'Datasets', icon: 'bi-database' },
  { id: 'analytics', label: 'Analytics', icon: 'bi-bar-chart-line' },
  { id: 'settings', label: 'Settings', icon: 'bi-gear' },
];

export default function App() {
  const [activePage, setActivePage] = useState('datasets');
  const [selectedDataset, setSelectedDataset] = useState(datasets[0]);

  return (
    <div className="app-layout bg-body-tertiary">
      <aside className="sidebar bg-white border-end">
        <div className="px-4 py-3 border-bottom">
          <h1 className="h5 mb-0">BDFleVi</h1>
          <div className="small text-secondary">Big Data Flexible Visualizer</div>
        </div>
        <nav className="nav nav-pills flex-column gap-1 p-3">
          {navItems.map((item) => (
            <button
              key={item.id}
              type="button"
              className={`nav-link text-start fw-semibold ${activePage === item.id ? 'active' : 'text-body'}`}
              onClick={() => setActivePage(item.id)}
            >
              <i className={`bi ${item.icon} me-2`} aria-hidden="true" />
              {item.label}
            </button>
          ))}
        </nav>
      </aside>

      <main className="content-area">
        {activePage === 'datasets' && (
          <DatasetsPage
            selectedDataset={selectedDataset}
            onAnalyze={(dataset) => {
              setSelectedDataset(dataset);
              setActivePage('analytics');
            }}
          />
        )}
        {activePage === 'analytics' && <AnalyticsPage selectedDataset={selectedDataset} />}
        {activePage === 'settings' && <SettingsPage />}
      </main>
    </div>
  );
}

function PageHeader({ title, description, children }) {
  return (
    <div className="d-flex flex-wrap align-items-start justify-content-between gap-3 mb-4">
      <div>
        <h2 className="h4 mb-1">{title}</h2>
        <p className="text-secondary mb-0">{description}</p>
      </div>
      {children}
    </div>
  );
}

function DatasetsPage({ selectedDataset, onAnalyze }) {
  return (
    <section>
      <PageHeader title="Datasets" description="Upload, review, and manage data files before analysis.">
        <span className="badge text-bg-light border">API {apiBaseUrl}/api/v1</span>
      </PageHeader>

      <div className="upload-zone bg-white rounded-3 border border-2 border-dashed p-5 text-center mb-4">
        <div className="upload-icon rounded-circle bg-body-tertiary mx-auto mb-3">
          <i className="bi bi-upload" aria-hidden="true" />
        </div>
        <h3 className="h6 mb-1">Upload New Dataset</h3>
        <p className="text-secondary small mb-3">
          Drag and drop a CSV or JSON file here, or select it from your device.
        </p>
        <button type="button" className="btn btn-dark btn-sm px-4">Select File</button>
      </div>

      <div className="card border-0 shadow-sm">
        <div className="table-responsive">
          <table className="table align-middle mb-0">
            <thead className="table-light">
              <tr>
                <th scope="col">Dataset Name</th>
                <th scope="col">Size</th>
                <th scope="col">Upload Date</th>
                <th scope="col">Server Processing Status</th>
                <th scope="col" className="text-end">Actions</th>
              </tr>
            </thead>
            <tbody>
              {datasets.map((dataset) => (
                <tr key={dataset.id} className={dataset.id === selectedDataset.id ? 'table-active' : undefined}>
                  <td className="fw-semibold">{dataset.name}</td>
                  <td className="text-secondary">{dataset.size}</td>
                  <td className="text-secondary">{dataset.date}</td>
                  <td>
                    {dataset.status === 'Processing' && (
                      <span className="spinner-border spinner-border-sm text-secondary me-2" aria-hidden="true" />
                    )}
                    <span className={`badge rounded-pill text-bg-${dataset.badge}`}>{dataset.status}</span>
                  </td>
                  <td className="text-end">
                    <button type="button" className="btn btn-link btn-sm text-decoration-none" onClick={() => onAnalyze(dataset)}>
                      Analyze
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </section>
  );
}

function AnalyticsPage({ selectedDataset }) {
  const [viewMode, setViewMode] = useState('aggregated');
  const [showPrimary, setShowPrimary] = useState(true);
  const [showSecondary, setShowSecondary] = useState(true);
  const [categories, setCategories] = useState({ categoryA: true, categoryB: true, categoryC: true });
  const visibleSeries = useMemo(() => ({ primary: showPrimary, secondary: showSecondary }), [showPrimary, showSecondary]);

  return (
    <section className="analytics-grid">
      <aside className="toolbar-panel bg-white border-end">
        <div className="p-4">
          <h2 className="h6 mb-3">View Mode</h2>
          <div className="btn-group w-100 mb-4" role="group" aria-label="View mode">
            <button type="button" className={`btn btn-sm ${viewMode === 'aggregated' ? 'btn-dark' : 'btn-outline-secondary'}`} onClick={() => setViewMode('aggregated')}>
              Aggregated
            </button>
            <button type="button" className={`btn btn-sm ${viewMode === 'detailed' ? 'btn-dark' : 'btn-outline-secondary'}`} onClick={() => setViewMode('detailed')}>
              Detailed
            </button>
          </div>

          <label className="form-label fw-semibold" htmlFor="chartType">Chart Type</label>
          <select id="chartType" className="form-select form-select-sm mb-4" defaultValue="line">
            <option value="line">Line Chart</option>
            <option value="bar">Bar Chart</option>
            <option value="scatter">Scatter Plot</option>
          </select>

          <h2 className="h6 mb-3">Display Metrics</h2>
          <MetricSwitch id="primaryMetric" label="Primary Metric" checked={showPrimary} onChange={setShowPrimary} />
          <MetricSwitch id="secondaryMetric" label="Secondary Metric" checked={showSecondary} onChange={setShowSecondary} />

          <hr />

          <h2 className="h6 mb-3">Categories</h2>
          {Object.entries(categories).map(([key, checked], index) => (
            <div className="form-check mb-2" key={key}>
              <input
                className="form-check-input"
                type="checkbox"
                id={key}
                checked={checked}
                onChange={(event) => setCategories((current) => ({ ...current, [key]: event.target.checked }))}
              />
              <label className="form-check-label" htmlFor={key}>
                Category {String.fromCharCode(65 + index)}
              </label>
            </div>
          ))}

          <hr />

          <MetricSwitch id="simulateError" label="Simulate Error" checked={false} onChange={() => {}} muted />
        </div>
      </aside>

      <div className="p-4 p-lg-5">
        <PageHeader title="Analytics" description={`Visualizing ${selectedDataset.name} with server-side preprocessing.`}>
          <span className="badge text-bg-success">Stream Ready</span>
        </PageHeader>

        <div className="card border-0 shadow-sm mb-4">
          <div className="card-body">
            <DatasetChart visibleSeries={visibleSeries} />
          </div>
        </div>

        <div className="card border-0 shadow-sm">
          <div className="card-body">
            <div className="d-flex justify-content-between align-items-center mb-3">
              <h3 className="h6 mb-0">Timeline Zoom</h3>
              <span className="small text-secondary">Showing 20 of 20 data points</span>
            </div>
            <input className="form-range range-dark" type="range" min="1" max="20" defaultValue="20" />
            <div className="d-flex justify-content-between small text-secondary">
              <span>2026-05-01</span>
              <span>2026-05-20</span>
            </div>
          </div>
        </div>
      </div>
    </section>
  );
}

function MetricSwitch({ id, label, checked, onChange, muted = false }) {
  return (
    <div className="form-check form-switch d-flex justify-content-between align-items-center gap-3 ps-0 mb-2">
      <label className={muted ? 'form-check-label text-secondary' : 'form-check-label'} htmlFor={id}>
        {label}
      </label>
      <input
        className="form-check-input m-0"
        type="checkbox"
        role="switch"
        id={id}
        checked={checked}
        onChange={(event) => onChange(event.target.checked)}
        disabled={muted}
      />
    </div>
  );
}

function DatasetChart({ visibleSeries }) {
  const chartRef = useRef(null);

  useEffect(() => {
    if (!chartRef.current) {
      return undefined;
    }

    const chart = echarts.init(chartRef.current);
    chart.setOption({
      color: ['#0d6efd', '#00b894'],
      tooltip: { trigger: 'axis' },
      legend: { bottom: 0 },
      grid: { left: 48, right: 24, top: 24, bottom: 56 },
      xAxis: {
        type: 'category',
        boundaryGap: false,
        data: chartRows.map(([date]) => date),
      },
      yAxis: {
        type: 'value',
        min: 0,
        max: 140,
        splitLine: { lineStyle: { type: 'dashed' } },
      },
      series: [
        {
          name: 'Primary Metric',
          type: 'line',
          showSymbol: true,
          symbolSize: 6,
          data: visibleSeries.primary ? chartRows.map((row) => row[1]) : [],
        },
        {
          name: 'Secondary Metric',
          type: 'line',
          showSymbol: true,
          symbolSize: 6,
          data: visibleSeries.secondary ? chartRows.map((row) => row[2]) : [],
        },
      ],
    });

    const handleResize = () => chart.resize();
    window.addEventListener('resize', handleResize);

    return () => {
      window.removeEventListener('resize', handleResize);
      chart.dispose();
    };
  }, [visibleSeries]);

  return <div ref={chartRef} className="chart-canvas" role="img" aria-label="Dataset line chart" />;
}

function SettingsPage() {
  const [nullHandling, setNullHandling] = useState('Drop');

  return (
    <section className="settings-page">
      <PageHeader
        title="Data Preprocessing & Aggregation Configuration"
        description="Configure server-side processing pipelines for performance and accuracy."
      />

      <div className="vstack gap-4">
        <div className="card border-0 shadow-sm">
          <div className="card-body p-4">
            <h3 className="h6">Server-Side Binned Aggregation Rules</h3>
            <p className="text-secondary small">
              Control data reduction step size to prevent browser runtime crashes and optimize rendering.
            </p>
            <label htmlFor="binSize" className="form-label fw-semibold">Data Reduction Step Size</label>
            <select id="binSize" className="form-select" defaultValue="100">
              <option value="25">Fine aggregation</option>
              <option value="100">Balanced aggregation</option>
              <option value="500">Hourly aggregation</option>
              <option value="1000">High-density aggregation</option>
            </select>
            <div className="form-text">Higher aggregation intervals reduce data density for large datasets.</div>
          </div>
        </div>

        <div className="card border-0 shadow-sm">
          <div className="card-body p-4">
            <h3 className="h6">Data Veracity and Cleaning Parameters</h3>
            <p className="text-secondary small">Define how the system handles missing or incomplete data during processing.</p>

            <div className="vstack gap-3">
              <NullHandlingOption
                id="drop"
                title="Ignore/Exclude records"
                description="Remove all records containing null values from the dataset."
                value="Drop"
                checked={nullHandling === 'Drop'}
                onChange={setNullHandling}
              />
              <NullHandlingOption
                id="mean"
                title="Fill with mean values"
                description="Replace null numeric values with the calculated column mean."
                value="FillWithMean"
                checked={nullHandling === 'FillWithMean'}
                onChange={setNullHandling}
              />
              <NullHandlingOption
                id="interpolate"
                title="Interpolate via surrounding markers"
                description="Calculate missing values using nearby points. Best for time-series data."
                value="Interpolate"
                checked={nullHandling === 'Interpolate'}
                onChange={setNullHandling}
              />
            </div>
          </div>
        </div>
      </div>

      <div className="d-flex justify-content-end gap-2 mt-4">
        <button type="button" className="btn btn-outline-secondary px-4">Cancel</button>
        <button type="button" className="btn btn-dark px-4">Apply Configuration Changes</button>
      </div>
    </section>
  );
}

function NullHandlingOption({ id, title, description, value, checked, onChange }) {
  return (
    <label className={`border rounded-3 p-3 d-flex gap-3 ${checked ? 'bg-body-tertiary' : 'bg-white'}`} htmlFor={id}>
      <input
        id={id}
        className="form-check-input mt-1"
        type="radio"
        name="nullHandling"
        value={value}
        checked={checked}
        onChange={() => onChange(value)}
      />
      <span>
        <span className="d-block fw-semibold">{title}</span>
        <span className="d-block small text-secondary">{description}</span>
      </span>
    </label>
  );
}
