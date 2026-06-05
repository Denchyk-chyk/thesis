import { useCallback, useEffect, useMemo, useRef, useState } from 'react';

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5255';
const apiBasePath = `${apiBaseUrl}/api/v1`;
const authStorageKey = 'bdflevi.auth';
const processingSettingsStorageKey = 'bdflevi.processingSettings';

const defaultProcessingSettings = {
  chartType: 'line',
  nullHandlingMode: 'Drop',
  normalizationMode: 'None',
  binSize: 100,
};

const navItems = [
  { id: 'datasets', label: 'Datasets', icon: 'bi-database' },
  { id: 'analytics', label: 'Analytics', icon: 'bi-bar-chart-line' },
  { id: 'settings', label: 'Settings', icon: 'bi-gear' },
];

function readStoredAuth() {
  try {
    const stored = localStorage.getItem(authStorageKey);
    return stored ? JSON.parse(stored) : null;
  } catch {
    localStorage.removeItem(authStorageKey);
    return null;
  }
}

function readStoredProcessingSettings() {
  try {
    const stored = localStorage.getItem(processingSettingsStorageKey);
    return normalizeProcessingSettings(stored ? JSON.parse(stored) : {});
  } catch {
    localStorage.removeItem(processingSettingsStorageKey);
    return defaultProcessingSettings;
  }
}

function normalizeProcessingSettings(settings) {
  return {
    chartType: ['line', 'bar', 'scatter'].includes(settings.chartType)
      ? settings.chartType
      : defaultProcessingSettings.chartType,
    nullHandlingMode: ['Drop', 'FillWithMean', 'Interpolate'].includes(settings.nullHandlingMode)
      ? settings.nullHandlingMode
      : defaultProcessingSettings.nullHandlingMode,
    normalizationMode: ['None', 'MinMax', 'ZScore'].includes(settings.normalizationMode)
      ? settings.normalizationMode
      : defaultProcessingSettings.normalizationMode,
    binSize: Math.max(1, Number(settings.binSize) || defaultProcessingSettings.binSize),
  };
}

async function readApiError(response) {
  const fallback = `Request failed with status ${response.status}.`;
  try {
    const payload = await response.json();
    return payload.detail || payload.title || fallback;
  } catch {
    return fallback;
  }
}

async function apiFetch(path, { token, ...options } = {}) {
  const headers = new Headers(options.headers);
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  const response = await fetch(`${apiBasePath}${path}`, {
    ...options,
    headers,
  });

  if (!response.ok) {
    throw new Error(await readApiError(response));
  }

  if (response.status === 204) {
    return null;
  }

  return response.json();
}

export default function App() {
  const [auth, setAuth] = useState(() => readStoredAuth());
  const [processingSettings, setProcessingSettings] = useState(() => readStoredProcessingSettings());
  const [activePage, setActivePage] = useState('datasets');
  const [datasets, setDatasets] = useState([]);
  const [selectedDatasetId, setSelectedDatasetId] = useState(null);
  const [datasetsLoading, setDatasetsLoading] = useState(false);
  const [datasetsError, setDatasetsError] = useState('');

  const selectedDataset = useMemo(
    () => datasets.find((dataset) => dataset.id === selectedDatasetId) ?? datasets[0] ?? null,
    [datasets, selectedDatasetId],
  );

  const handleAuth = useCallback((nextAuth) => {
    localStorage.setItem(authStorageKey, JSON.stringify(nextAuth));
    setAuth(nextAuth);
  }, []);

  const handleLogout = useCallback(() => {
    localStorage.removeItem(authStorageKey);
    setAuth(null);
    setDatasets([]);
    setSelectedDatasetId(null);
    setActivePage('datasets');
  }, []);

  const handleSaveProcessingSettings = useCallback((nextSettings) => {
    const normalized = normalizeProcessingSettings(nextSettings);
    localStorage.setItem(processingSettingsStorageKey, JSON.stringify(normalized));
    setProcessingSettings(normalized);
  }, []);

  const loadDatasets = useCallback(async () => {
    if (!auth?.accessToken) {
      return;
    }

    setDatasetsLoading(true);
    setDatasetsError('');
    try {
      const result = await apiFetch('/datasets', { token: auth.accessToken });
      setDatasets(result);
      setSelectedDatasetId((current) => {
        if (current && result.some((dataset) => dataset.id === current)) {
          return current;
        }

        return result[0]?.id ?? null;
      });
    } catch (error) {
      setDatasetsError(error.message);
    } finally {
      setDatasetsLoading(false);
    }
  }, [auth?.accessToken]);

  useEffect(() => {
    loadDatasets();
  }, [loadDatasets]);

  if (!auth) {
    return <AuthPage onAuthenticated={handleAuth} />;
  }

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
        <div className="mt-auto p-3 border-top">
          <div className="small text-secondary text-truncate">{auth.user.email}</div>
          <button type="button" className="btn btn-outline-secondary btn-sm w-100 mt-2" onClick={handleLogout}>
            Sign out
          </button>
        </div>
      </aside>

      <main className="content-area">
        {activePage === 'datasets' && (
          <DatasetsPage
            token={auth.accessToken}
            datasets={datasets}
            selectedDataset={selectedDataset}
            isLoading={datasetsLoading}
            error={datasetsError}
            onRefresh={loadDatasets}
            onSelectDataset={(dataset) => setSelectedDatasetId(dataset.id)}
            onAnalyze={(dataset) => {
              setSelectedDatasetId(dataset.id);
              setActivePage('analytics');
            }}
          />
        )}
        {activePage === 'analytics' && (
          <AnalyticsPage
            token={auth.accessToken}
            selectedDataset={selectedDataset}
            processingSettings={processingSettings}
          />
        )}
        {activePage === 'settings' && (
          <SettingsPage
            settings={processingSettings}
            onSave={handleSaveProcessingSettings}
          />
        )}
      </main>
    </div>
  );
}

function AuthPage({ onAuthenticated }) {
  const [mode, setMode] = useState('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [displayName, setDisplayName] = useState('');
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [error, setError] = useState('');

  async function handleSubmit(event) {
    event.preventDefault();
    setIsSubmitting(true);
    setError('');

    try {
      const payload = mode === 'register'
        ? { email, password, displayName }
        : { email, password };
      const result = await apiFetch(`/auth/${mode === 'register' ? 'register' : 'login'}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload),
      });
      onAuthenticated(result);
    } catch (submitError) {
      setError(submitError.message);
    } finally {
      setIsSubmitting(false);
    }
  }

  return (
    <main className="auth-page bg-body-tertiary">
      <section className="card border-0 shadow-sm auth-card">
        <div className="card-body p-4 p-lg-5">
          <p className="text-primary fw-semibold mb-2">Big Data Flexible Visualizer</p>
          <h1 className="h3 mb-2">Welcome to BDFleVi</h1>
          <p className="text-secondary mb-4">Sign in to upload datasets and prepare visualizations.</p>

          <div className="btn-group w-100 mb-4" role="group" aria-label="Authentication mode">
            <button
              type="button"
              className={`btn ${mode === 'login' ? 'btn-dark' : 'btn-outline-secondary'}`}
              onClick={() => setMode('login')}
            >
              Login
            </button>
            <button
              type="button"
              className={`btn ${mode === 'register' ? 'btn-dark' : 'btn-outline-secondary'}`}
              onClick={() => setMode('register')}
            >
              Register
            </button>
          </div>

          {error && <div className="alert alert-danger py-2">{error}</div>}

          <form className="vstack gap-3" onSubmit={handleSubmit}>
            {mode === 'register' && (
              <div>
                <label className="form-label fw-semibold" htmlFor="displayName">Display Name</label>
                <input
                  id="displayName"
                  className="form-control"
                  value={displayName}
                  onChange={(event) => setDisplayName(event.target.value)}
                  placeholder="Test User"
                  required
                />
              </div>
            )}
            <div>
              <label className="form-label fw-semibold" htmlFor="email">Email</label>
              <input
                id="email"
                className="form-control"
                type="email"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                placeholder="user@example.com"
                required
              />
            </div>
            <div>
              <label className="form-label fw-semibold" htmlFor="password">Password</label>
              <input
                id="password"
                className="form-control"
                type="password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                placeholder="Password123!"
                minLength={8}
                required
              />
            </div>
            <button type="submit" className="btn btn-dark" disabled={isSubmitting}>
              {isSubmitting && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
              {mode === 'register' ? 'Create Account' : 'Login'}
            </button>
          </form>
        </div>
      </section>
    </main>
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

function DatasetsPage({
  token,
  datasets,
  selectedDataset,
  isLoading,
  error,
  onRefresh,
  onSelectDataset,
  onAnalyze,
}) {
  const fileInputRef = useRef(null);
  const [selectedFile, setSelectedFile] = useState(null);
  const [uploadError, setUploadError] = useState('');
  const [isUploading, setIsUploading] = useState(false);
  const [deletingDatasetId, setDeletingDatasetId] = useState(null);

  async function uploadFile(file) {
    if (!file) {
      return;
    }

    setSelectedFile(file);
    setIsUploading(true);
    setUploadError('');

    const formData = new FormData();
    formData.append('file', file);

    try {
      await apiFetch('/datasets', {
        method: 'POST',
        token,
        body: formData,
      });
      await onRefresh();
      setSelectedFile(null);
      if (fileInputRef.current) {
        fileInputRef.current.value = '';
      }
    } catch (uploadFailure) {
      setUploadError(uploadFailure.message);
    } finally {
      setIsUploading(false);
    }
  }

  async function handleDelete(datasetId) {
    setDeletingDatasetId(datasetId);
    try {
      await apiFetch(`/datasets/${datasetId}`, {
        method: 'DELETE',
        token,
      });
      await onRefresh();
    } catch (deleteFailure) {
      setUploadError(deleteFailure.message);
    } finally {
      setDeletingDatasetId(null);
    }
  }

  return (
    <section>
      <PageHeader title="Datasets" description="Upload, review, and manage data files before analysis.">
        <div className="d-flex gap-2">
          <button type="button" className="btn btn-outline-secondary btn-sm" onClick={onRefresh} disabled={isLoading}>
            <i className="bi bi-arrow-clockwise me-1" aria-hidden="true" />
            Refresh
          </button>
          <span className="badge text-bg-light border align-self-center">API {apiBasePath}</span>
        </div>
      </PageHeader>

      {(error || uploadError) && <div className="alert alert-danger">{error || uploadError}</div>}

      <div
        className="upload-zone bg-white rounded-3 border border-2 border-dashed p-5 text-center mb-4"
        onDragOver={(event) => event.preventDefault()}
        onDrop={(event) => {
          event.preventDefault();
          uploadFile(event.dataTransfer.files?.[0]);
        }}
      >
        <div className="upload-icon rounded-circle bg-body-tertiary mx-auto mb-3">
          <i className="bi bi-upload" aria-hidden="true" />
        </div>
        <h3 className="h6 mb-1">Upload New Dataset</h3>
        <p className="text-secondary small mb-3">
          Drag and drop a CSV or JSON file here, or select it from your device.
        </p>
        {selectedFile && <p className="small fw-semibold mb-3">{selectedFile.name}</p>}
        <input
          ref={fileInputRef}
          className="visually-hidden"
          type="file"
          aria-label="Dataset file"
          accept=".csv,.json,text/csv,application/json"
          onChange={(event) => uploadFile(event.target.files?.[0])}
        />
        <button
          type="button"
          className="btn btn-dark btn-sm px-4"
          onClick={() => fileInputRef.current?.click()}
          disabled={isUploading}
        >
          {isUploading && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
          Select File
        </button>
      </div>

      <div className="card border-0 shadow-sm">
        <div className="table-responsive">
          <table className="table align-middle mb-0">
            <thead className="table-light">
              <tr>
                <th scope="col">Dataset Name</th>
                <th scope="col">Format</th>
                <th scope="col">Records</th>
                <th scope="col">Upload Date</th>
                <th scope="col">Server Processing Status</th>
                <th scope="col" className="text-end">Actions</th>
              </tr>
            </thead>
            <tbody>
              {isLoading && (
                <tr>
                  <td colSpan="6" className="text-center text-secondary py-4">
                    <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />
                    Loading datasets
                  </td>
                </tr>
              )}
              {!isLoading && datasets.length === 0 && (
                <tr>
                  <td colSpan="6" className="text-center text-secondary py-4">
                    No datasets yet. Upload a CSV or JSON file to begin.
                  </td>
                </tr>
              )}
              {!isLoading && datasets.map((dataset) => (
                <tr key={dataset.id} className={dataset.id === selectedDataset?.id ? 'table-active' : undefined}>
                  <td className="fw-semibold">
                    <button type="button" className="btn btn-link p-0 text-body text-decoration-none fw-semibold" onClick={() => onSelectDataset(dataset)}>
                      {dataset.fileName}
                    </button>
                  </td>
                  <td className="text-secondary">{dataset.format}</td>
                  <td className="text-secondary">{dataset.recordCount.toLocaleString()}</td>
                  <td className="text-secondary">{formatDate(dataset.createdAt)}</td>
                  <td>
                    <span className={`badge rounded-pill text-bg-${statusBadge(dataset.status)}`}>
                      {dataset.status}
                    </span>
                  </td>
                  <td className="text-end">
                    <div className="btn-group btn-group-sm">
                      <button type="button" className="btn btn-outline-primary" onClick={() => onAnalyze(dataset)}>
                        Analyze
                      </button>
                      <button
                        type="button"
                        className="btn btn-outline-danger"
                        onClick={() => handleDelete(dataset.id)}
                        disabled={deletingDatasetId === dataset.id}
                      >
                        {deletingDatasetId === dataset.id ? 'Deleting' : 'Delete'}
                      </button>
                    </div>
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

function AnalyticsPage({ token, selectedDataset, processingSettings }) {
  const [viewMode, setViewMode] = useState('aggregated');
  const [chartType, setChartType] = useState(processingSettings.chartType);
  const [nullHandlingMode, setNullHandlingMode] = useState(processingSettings.nullHandlingMode);
  const [normalizationMode, setNormalizationMode] = useState(processingSettings.normalizationMode);
  const [binSize, setBinSize] = useState(processingSettings.binSize);
  const [xAxisColumn, setXAxisColumn] = useState('');
  const [yAxisColumn, setYAxisColumn] = useState('');
  const [categories, setCategories] = useState({ categoryA: true, categoryB: true, categoryC: true });
  const [job, setJob] = useState(createEmptyJobState());
  const [isStreaming, setIsStreaming] = useState(false);
  const streamAbortRef = useRef(null);

  const columns = selectedDataset?.columns ?? [];
  const numericColumns = useMemo(
    () => columns.filter((column) => column.type === 'Number'),
    [columns],
  );
  const hasColumns = columns.length > 0;
  const hasNumericColumns = numericColumns.length > 0;
  const datasetIsReady = !selectedDataset || selectedDataset.status === 'Ready';
  const validationMessage = getVisualizationValidationMessage({
    selectedDataset,
    hasColumns,
    hasNumericColumns,
    datasetIsReady,
    xAxisColumn,
    yAxisColumn,
  });
  const canRunVisualization = !validationMessage && !isStreaming;

  useEffect(() => {
    if (isStreaming) {
      return;
    }

    setChartType(processingSettings.chartType);
    setNullHandlingMode(processingSettings.nullHandlingMode);
    setNormalizationMode(processingSettings.normalizationMode);
    setBinSize(processingSettings.binSize);
  }, [isStreaming, processingSettings]);

  useEffect(() => {
    if (!selectedDataset) {
      setXAxisColumn('');
      setYAxisColumn('');
      setJob(createEmptyJobState());
      return;
    }

    const nextXAxis = selectedDataset.columns?.[0]?.name ?? '';
    const nextYAxis = selectedDataset.columns?.find((column) => column.type === 'Number')?.name ?? '';

    setXAxisColumn(nextXAxis);
    setYAxisColumn(nextYAxis);
    setJob(createEmptyJobState());
  }, [selectedDataset?.id]);

  useEffect(() => () => {
    streamAbortRef.current?.abort();
  }, []);

  async function runVisualization() {
    if (!canRunVisualization) {
      return;
    }

    streamAbortRef.current?.abort();
    const abortController = new AbortController();
    streamAbortRef.current = abortController;
    setIsStreaming(true);
    setJob(createRunningJobState(selectedDataset.recordCount));

    try {
      const created = await apiFetch('/visualizations', {
        method: 'POST',
        token,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          datasetId: selectedDataset.id,
          options: {
            nullHandlingMode,
            normalizationMode,
            binSize: Number(binSize),
            xAxisColumn,
            yAxisColumn,
            filters: [],
          },
        }),
      });

      setJob((current) => ({
        ...current,
        jobId: created.jobId,
        status: created.status,
        stage: 'Queued',
      }));

      await readVisualizationStream(created.streamUrl, token, abortController.signal, (streamEvent) => {
        setJob((current) => applyStreamEvent(current, streamEvent));
      });
    } catch (error) {
      if (abortController.signal.aborted) {
        return;
      }

      setJob((current) => ({
        ...current,
        status: 'Failed',
        stage: 'Failed',
        error: error.message,
      }));
    } finally {
      if (streamAbortRef.current === abortController) {
        streamAbortRef.current = null;
      }
      setIsStreaming(false);
    }
  }

  async function cancelVisualization() {
    if (!job.jobId) {
      streamAbortRef.current?.abort();
      setIsStreaming(false);
      return;
    }

    try {
      await apiFetch(`/visualizations/${job.jobId}/cancel`, {
        method: 'POST',
        token,
      });
    } catch (error) {
      setJob((current) => ({
        ...current,
        error: error.message,
      }));
    } finally {
      streamAbortRef.current?.abort();
      setJob((current) => ({
        ...current,
        status: current.status === 'Completed' ? current.status : 'Canceled',
        stage: current.stage === 'Completed' ? current.stage : 'Canceled',
      }));
      setIsStreaming(false);
    }
  }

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
          <select
            id="chartType"
            className="form-select form-select-sm mb-4"
            value={chartType}
            onChange={(event) => setChartType(event.target.value)}
          >
            <option value="line">Line Chart</option>
            <option value="bar">Bar Chart</option>
            <option value="scatter">Scatter Plot</option>
          </select>

          <h2 className="h6 mb-3">Data Mapping</h2>
          <label className="form-label fw-semibold" htmlFor="xAxisColumn">X-Axis Column</label>
          <select
            id="xAxisColumn"
            className="form-select form-select-sm mb-3"
            value={xAxisColumn}
            onChange={(event) => setXAxisColumn(event.target.value)}
            disabled={!selectedDataset || isStreaming}
          >
            {!hasColumns && <option value="">No columns available</option>}
            {columns.map((column) => (
              <option key={column.name} value={column.name}>{column.name}</option>
            ))}
          </select>

          <label className="form-label fw-semibold" htmlFor="yAxisColumn">Y-Axis Column</label>
          <select
            id="yAxisColumn"
            className="form-select form-select-sm mb-4"
            value={yAxisColumn}
            onChange={(event) => setYAxisColumn(event.target.value)}
            disabled={!selectedDataset || !hasNumericColumns || isStreaming}
          >
            {!hasNumericColumns && <option value="">No numeric columns available</option>}
            {numericColumns.map((column) => (
              <option key={column.name} value={column.name}>{column.name}</option>
            ))}
          </select>

          <h2 className="h6 mb-3">Preprocessing</h2>
          <label className="form-label fw-semibold" htmlFor="nullHandlingMode">Null Handling</label>
          <select
            id="nullHandlingMode"
            className="form-select form-select-sm mb-3"
            value={nullHandlingMode}
            onChange={(event) => setNullHandlingMode(event.target.value)}
            disabled={isStreaming}
          >
            <option value="Drop">Drop Records</option>
            <option value="FillWithMean">Fill With Mean</option>
            <option value="Interpolate">Interpolate</option>
          </select>

          <label className="form-label fw-semibold" htmlFor="normalizationMode">Normalization</label>
          <select
            id="normalizationMode"
            className="form-select form-select-sm mb-3"
            value={normalizationMode}
            onChange={(event) => setNormalizationMode(event.target.value)}
            disabled={isStreaming}
          >
            <option value="None">None</option>
            <option value="MinMax">Min-Max</option>
            <option value="ZScore">Z-Score</option>
          </select>

          <label className="form-label fw-semibold" htmlFor="binSize">Bin Size</label>
          <input
            id="binSize"
            className="form-control form-control-sm mb-4"
            type="number"
            min="1"
            value={binSize}
            onChange={(event) => setBinSize(event.target.value)}
            disabled={isStreaming}
          />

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

          <div className="d-grid gap-2">
            {validationMessage && (
              <div className="alert alert-warning py-2 small mb-1" role="alert">
                {validationMessage}
              </div>
            )}
            <button
              type="button"
              className="btn btn-dark btn-sm"
              onClick={runVisualization}
              disabled={!canRunVisualization}
            >
              {isStreaming && <span className="spinner-border spinner-border-sm me-2" aria-hidden="true" />}
              Run Visualization
            </button>
            <button
              type="button"
              className="btn btn-outline-secondary btn-sm"
              onClick={cancelVisualization}
              disabled={!isStreaming && job.status !== 'Running' && job.status !== 'Queued'}
            >
              Cancel Job
            </button>
          </div>
        </div>
      </aside>

      <div className="p-4 p-lg-5">
        <PageHeader
          title="Analytics"
          description={selectedDataset ? `Visualizing ${selectedDataset.fileName} with server-side preprocessing.` : 'Upload a dataset before running analytics.'}
        >
          <span className={`badge ${selectedDataset ? 'text-bg-success' : 'text-bg-secondary'}`}>
            {job.status === 'Idle' ? (selectedDataset ? 'Dataset Selected' : 'No Dataset') : job.status}
          </span>
        </PageHeader>

        {job.error && <div className="alert alert-danger">{job.error}</div>}
        {job.status === 'Canceled' && (
          <div className="alert alert-secondary">The visualization job was canceled before completion.</div>
        )}
        {!selectedDataset && (
          <EmptyState
            icon="bi-database"
            title="No dataset selected"
            description="Upload or select a dataset before running analytics."
          />
        )}
        {selectedDataset && !hasColumns && (
          <EmptyState
            icon="bi-columns-gap"
            title="Dataset columns are unavailable"
            description="Refresh the dataset list or upload a file with a detectable header/schema."
          />
        )}
        {selectedDataset && hasColumns && !hasNumericColumns && (
          <EmptyState
            icon="bi-123"
            title="No numeric metric column detected"
            description="Visualization requires at least one numeric column for the y-axis metric."
          />
        )}

        <div className="card border-0 shadow-sm mb-4">
          <div className="card-body">
            <div className="d-flex flex-wrap justify-content-between gap-2 mb-2">
              <div>
                <h3 className="h6 mb-1">Visualization Job</h3>
                <div className="small text-secondary">
                  {job.stage} · {formatRecordProgress(job)}
                </div>
              </div>
              <div className="small text-secondary text-end">
                {job.jobId ? `Job ${job.jobId.slice(0, 8)}` : 'No active job'}
              </div>
            </div>
            <div className="progress" role="progressbar" aria-label="Visualization progress" aria-valuenow={job.progressPercent} aria-valuemin="0" aria-valuemax="100">
              <div className="progress-bar bg-dark" style={{ width: `${job.progressPercent}%` }}>
                {job.progressPercent}%
              </div>
            </div>
            <div className="d-flex flex-wrap justify-content-between gap-2 small text-secondary mt-2">
              <span>{job.points.length.toLocaleString()} points streamed</span>
              <span>{getJobStatusHint(job.status)}</span>
            </div>
          </div>
        </div>

        <div className="card border-0 shadow-sm mb-4">
          <div className="card-body">
            <div className="chart-shell">
              {job.points.length > 0 && (
                <DatasetChart
                  chartType={chartType}
                  points={job.points}
                  yAxisColumn={yAxisColumn || 'Value'}
                />
              )}
              {job.points.length === 0 && (
                <div className="chart-empty-state">
                  <i className="bi bi-graph-up" aria-hidden="true" />
                  <h3 className="h6 mb-1">No streamed points yet</h3>
                  <p className="small text-secondary mb-0">
                    {isStreaming
                      ? 'The server is preparing the first chart points.'
                      : 'Run a visualization to stream chart points from the backend.'}
                  </p>
                </div>
              )}
            </div>
          </div>
        </div>

        <div className="card border-0 shadow-sm">
          <div className="card-body">
            <div className="d-flex justify-content-between align-items-center mb-3">
              <h3 className="h6 mb-0">Timeline Zoom</h3>
              <span className="small text-secondary">
                Showing {job.points.length.toLocaleString()} streamed data points
              </span>
            </div>
            <input className="form-range range-dark" type="range" min="1" max={Math.max(1, job.points.length)} value={Math.max(1, job.points.length)} readOnly />
            <div className="d-flex justify-content-between small text-secondary">
              <span>{job.points[0]?.x ?? 'Start'}</span>
              <span>{job.points[job.points.length - 1]?.x ?? 'End'}</span>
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

function EmptyState({ icon, title, description }) {
  return (
    <div className="empty-state bg-white border rounded-3 shadow-sm mb-4">
      <i className={`bi ${icon}`} aria-hidden="true" />
      <div>
        <h3 className="h6 mb-1">{title}</h3>
        <p className="text-secondary small mb-0">{description}</p>
      </div>
    </div>
  );
}

function DatasetChart({ chartType, points, yAxisColumn }) {
  const chartRef = useRef(null);

  useEffect(() => {
    if (!chartRef.current) {
      return undefined;
    }

    let chart;
    let isDisposed = false;

    import('./charts/echartsRuntime.js').then(({ initChart }) => {
      if (isDisposed || !chartRef.current) {
        return;
      }

      chart = initChart(chartRef.current);
      chart.setOption({
        color: ['#0d6efd', '#00b894'],
        tooltip: { trigger: 'axis' },
        legend: { bottom: 0 },
        grid: { left: 48, right: 24, top: 24, bottom: 56 },
        xAxis: {
          type: 'category',
          boundaryGap: false,
          data: points.map((point) => point.x),
        },
        yAxis: {
          type: 'value',
          splitLine: { lineStyle: { type: 'dashed' } },
        },
        series: [
          {
            name: yAxisColumn,
            type: chartType,
            showSymbol: true,
            symbolSize: 6,
            data: points.map((point) => point.y),
          },
        ],
      });
    });

    const handleResize = () => chart?.resize();
    window.addEventListener('resize', handleResize);

    return () => {
      isDisposed = true;
      window.removeEventListener('resize', handleResize);
      chart?.dispose();
    };
  }, [chartType, points, yAxisColumn]);

  return <div ref={chartRef} className="chart-canvas" role="img" aria-label="Dataset line chart" />;
}

function SettingsPage({ settings, onSave }) {
  const [draft, setDraft] = useState(settings);
  const [savedMessage, setSavedMessage] = useState('');

  useEffect(() => {
    setDraft(settings);
  }, [settings]);

  function updateDraft(field, value) {
    setDraft((current) => ({
      ...current,
      [field]: value,
    }));
    setSavedMessage('');
  }

  function handleSubmit(event) {
    event.preventDefault();
    onSave(draft);
    setSavedMessage('Default processing settings were saved.');
  }

  function handleCancel() {
    setDraft(settings);
    setSavedMessage('');
  }

  function handleReset() {
    setDraft(defaultProcessingSettings);
    setSavedMessage('');
  }

  return (
    <section className="settings-page">
      <PageHeader
        title="Data Preprocessing & Aggregation Configuration"
        description="Configure default options used when new visualization jobs are created."
      />

      {savedMessage && <div className="alert alert-success">{savedMessage}</div>}

      <form className="vstack gap-4" onSubmit={handleSubmit}>
        <div className="card border-0 shadow-sm">
          <div className="card-body p-4">
            <h3 className="h6">Server-Side Binned Aggregation Rules</h3>
            <p className="text-secondary small">
              Control data reduction step size to prevent browser runtime crashes and optimize rendering.
            </p>
            <label htmlFor="settingsBinSize" className="form-label fw-semibold">Data Reduction Step Size</label>
            <select
              id="settingsBinSize"
              className="form-select"
              value={draft.binSize}
              onChange={(event) => updateDraft('binSize', Number(event.target.value))}
            >
              <option value="25">Fine aggregation (25 records per bin)</option>
              <option value="100">Balanced aggregation (100 records per bin)</option>
              <option value="500">High-density aggregation (500 records per bin)</option>
              <option value="1000">Maximum reduction (1000 records per bin)</option>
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
                checked={draft.nullHandlingMode === 'Drop'}
                onChange={(value) => updateDraft('nullHandlingMode', value)}
              />
              <NullHandlingOption
                id="mean"
                title="Fill with mean values"
                description="Replace null numeric values with the calculated column mean."
                value="FillWithMean"
                checked={draft.nullHandlingMode === 'FillWithMean'}
                onChange={(value) => updateDraft('nullHandlingMode', value)}
              />
              <NullHandlingOption
                id="interpolate"
                title="Interpolate via surrounding markers"
                description="Calculate missing values using linear interpolation between numeric neighbors."
                value="Interpolate"
                checked={draft.nullHandlingMode === 'Interpolate'}
                onChange={(value) => updateDraft('nullHandlingMode', value)}
              />
            </div>
          </div>
        </div>

        <div className="card border-0 shadow-sm">
          <div className="card-body p-4">
            <h3 className="h6">Normalization and Chart Defaults</h3>
            <p className="text-secondary small">
              Choose the default numeric normalization and chart type for new analytics runs.
            </p>
            <div className="row g-3">
              <div className="col-md-6">
                <label className="form-label fw-semibold" htmlFor="settingsNormalizationMode">Normalization</label>
                <select
                  id="settingsNormalizationMode"
                  className="form-select"
                  value={draft.normalizationMode}
                  onChange={(event) => updateDraft('normalizationMode', event.target.value)}
                >
                  <option value="None">None</option>
                  <option value="MinMax">Min-Max</option>
                  <option value="ZScore">Z-Score</option>
                </select>
              </div>
              <div className="col-md-6">
                <label className="form-label fw-semibold" htmlFor="settingsChartType">Chart Type</label>
                <select
                  id="settingsChartType"
                  className="form-select"
                  value={draft.chartType}
                  onChange={(event) => updateDraft('chartType', event.target.value)}
                >
                  <option value="line">Line Chart</option>
                  <option value="bar">Bar Chart</option>
                  <option value="scatter">Scatter Plot</option>
                </select>
              </div>
            </div>
          </div>
        </div>

        <div className="d-flex flex-wrap justify-content-end gap-2">
          <button type="button" className="btn btn-outline-secondary px-4" onClick={handleCancel}>
            Cancel
          </button>
          <button type="button" className="btn btn-outline-secondary px-4" onClick={handleReset}>
            Reset to Defaults
          </button>
          <button type="submit" className="btn btn-dark px-4">
            Apply Configuration Changes
          </button>
        </div>
      </form>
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

function statusBadge(status) {
  if (status === 'Ready') {
    return 'success';
  }

  if (status === 'Failed') {
    return 'danger';
  }

  if (status === 'Processing') {
    return 'primary';
  }

  return 'secondary';
}

function formatDate(value) {
  if (!value) {
    return 'Unknown';
  }

  return new Intl.DateTimeFormat('en', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
  }).format(new Date(value));
}

function createEmptyJobState() {
  return {
    jobId: '',
    status: 'Idle',
    stage: 'NotStarted',
    progressPercent: 0,
    processedRecords: 0,
    totalRecords: 0,
    points: [],
    metadata: null,
    error: '',
  };
}

function createRunningJobState(totalRecords) {
  return {
    ...createEmptyJobState(),
    status: 'Queued',
    stage: 'Queued',
    totalRecords,
  };
}

function getVisualizationValidationMessage({
  selectedDataset,
  hasColumns,
  hasNumericColumns,
  datasetIsReady,
  xAxisColumn,
  yAxisColumn,
}) {
  if (!selectedDataset) {
    return 'Select a dataset before running analytics.';
  }

  if (!datasetIsReady) {
    return `Dataset status is ${selectedDataset.status}; wait until it is Ready.`;
  }

  if (!hasColumns) {
    return 'This dataset does not expose any columns yet.';
  }

  if (!hasNumericColumns) {
    return 'Select a dataset with at least one numeric column.';
  }

  if (!xAxisColumn || !yAxisColumn) {
    return 'Select both x-axis and y-axis columns.';
  }

  return '';
}

function formatRecordProgress(job) {
  const totalRecords = job.totalRecords?.toLocaleString?.() ?? 'unknown';
  return `${job.processedRecords.toLocaleString()} / ${totalRecords} records`;
}

function getJobStatusHint(status) {
  if (status === 'Completed') {
    return 'Stream completed';
  }

  if (status === 'Failed') {
    return 'Review the error message and retry';
  }

  if (status === 'Canceled') {
    return 'Run again when ready';
  }

  if (status === 'Running' || status === 'Queued') {
    return 'Waiting for streamed updates';
  }

  return 'Ready to run';
}

function applyStreamEvent(current, streamEvent) {
  const next = {
    ...current,
    status: streamEvent.status ?? current.status,
    stage: streamEvent.stage ?? current.stage,
    progressPercent: streamEvent.progressPercent ?? current.progressPercent,
    processedRecords: streamEvent.processedRecords ?? current.processedRecords,
    totalRecords: streamEvent.totalRecords ?? current.totalRecords,
    metadata: streamEvent.metadata ?? current.metadata,
    error: streamEvent.error ?? current.error,
  };

  if (streamEvent.jobId) {
    next.jobId = streamEvent.jobId;
  }

  if (streamEvent.point) {
    next.points = [...current.points, streamEvent.point];
  }

  return next;
}

async function readVisualizationStream(streamUrl, token, signal, onEvent) {
  const response = await fetch(new URL(streamUrl, apiBaseUrl), {
    headers: {
      Authorization: `Bearer ${token}`,
      Accept: 'application/x-ndjson',
    },
    signal,
  });

  if (!response.ok) {
    throw new Error(await readApiError(response));
  }

  if (!response.body) {
    throw new Error('Visualization stream response body is not available.');
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';

  while (true) {
    const { done, value } = await reader.read();
    if (done) {
      break;
    }

    buffer += decoder.decode(value, { stream: true });
    const lines = buffer.split('\n');
    buffer = lines.pop() ?? '';

    for (const line of lines) {
      const trimmed = line.trim();
      if (trimmed.length === 0) {
        continue;
      }

      onEvent(JSON.parse(trimmed));
    }
  }

  buffer += decoder.decode();
  if (buffer.trim().length > 0) {
    onEvent(JSON.parse(buffer));
  }
}
