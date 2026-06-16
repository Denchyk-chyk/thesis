import { useCallback, useEffect, useMemo, useRef, useState } from 'react';

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5255';
const apiBasePath = `${apiBaseUrl}/api/v1`;
const authStorageKey = 'bdflevi.auth';
const processingSettingsStorageKey = 'bdflevi.processingSettings';
const maxBrowserTimeoutMilliseconds = 2_147_483_647;
const tokenRefreshLeadTimeMilliseconds = 60_000;
const defaultChartRedrawIntervalSeconds = 2;
const streamingStrategyOptions = ['OverviewFirst', 'Chronological'];

const defaultProcessingSettings = {
  chartType: 'line',
  nullHandlingMode: 'Drop',
  normalizationMode: 'None',
  aggregationMethod: 'Average',
  binSize: 100,
  chartRedrawIntervalSeconds: defaultChartRedrawIntervalSeconds,
  streamingStrategy: 'OverviewFirst',
};

const navItems = [
  { id: 'datasets', label: 'Datasets', icon: 'bi-database' },
  { id: 'analytics', label: 'Analytics', icon: 'bi-bar-chart-line' },
  { id: 'settings', label: 'Settings', icon: 'bi-gear' },
];

// API errors are normalized early so UI code can display one predictable message shape.
class ApiError extends Error {
  constructor(message, status) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
  }
}

// Auth is kept in sessionStorage. The localStorage fallback migrates old sessions
// created before the app started using browser-session scoped tokens.
function readStoredAuthSession() {
  try {
    const stored = readStoredAuthToken();
    const auth = stored ? normalizeAuthPayload(JSON.parse(stored)) : null;

    if (auth && isAuthExpired(auth)) {
      removeStoredAuthToken();
      return {
        auth: null,
        notice: 'Your previous session expired. Please sign in again.',
      };
    }

    return { auth, notice: '' };
  } catch {
    removeStoredAuthToken();
    return { auth: null, notice: 'Saved session data was invalid. Please sign in again.' };
  }
}

function readStoredAuthToken() {
  const sessionValue = sessionStorage.getItem(authStorageKey);
  if (sessionValue) {
    localStorage.removeItem(authStorageKey);
    return sessionValue;
  }

  const legacyValue = localStorage.getItem(authStorageKey);
  if (legacyValue) {
    sessionStorage.setItem(authStorageKey, legacyValue);
    localStorage.removeItem(authStorageKey);
  }

  return legacyValue;
}

function writeStoredAuthToken(auth) {
  sessionStorage.setItem(authStorageKey, JSON.stringify(auth));
  localStorage.removeItem(authStorageKey);
}

function removeStoredAuthToken() {
  sessionStorage.removeItem(authStorageKey);
  localStorage.removeItem(authStorageKey);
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
    aggregationMethod: ['Average', 'Sum', 'Min', 'Max', 'Count', 'Median'].includes(settings.aggregationMethod)
      ? settings.aggregationMethod
      : defaultProcessingSettings.aggregationMethod,
    binSize: Math.max(1, Number(settings.binSize) || defaultProcessingSettings.binSize),
    chartRedrawIntervalSeconds: Math.max(
      0.25,
      Number(settings.chartRedrawIntervalSeconds) || defaultProcessingSettings.chartRedrawIntervalSeconds,
    ),
    streamingStrategy: streamingStrategyOptions.includes(settings.streamingStrategy)
      ? settings.streamingStrategy
      : defaultProcessingSettings.streamingStrategy,
  };
}

function getInitialAnalyticsSelection(dataset) {
  if (!dataset) {
    return {
      xAxisColumn: '',
      selectedYAxisColumns: [],
      categoryColumn: '',
    };
  }

  const firstColumn = dataset.columns?.[0]?.name ?? '';
  const firstNumericColumn = dataset.columns?.find((column) => column.type === 'Number')?.name ?? '';

  return {
    xAxisColumn: firstColumn,
    selectedYAxisColumns: firstNumericColumn ? [firstNumericColumn] : [],
    categoryColumn: '',
  };
}

function buildVisualizationRequest(dataset, options) {
  return {
    datasetId: dataset.id,
    options: {
      nullHandlingMode: options.nullHandlingMode,
      normalizationMode: options.normalizationMode,
      aggregationMethod: options.aggregationMethod,
      binSize: Number(options.binSize),
      xAxisColumn: options.xAxisColumn,
      yAxisColumn: options.selectedYAxisColumns[0] ?? '',
      yAxisColumns: options.selectedYAxisColumns,
      categoryColumn: options.categoryColumn || null,
      chartType: options.chartType,
      streamingStrategy: options.streamingStrategy,
      filters: [],
    },
  };
}

async function readApiError(response) {
  const fallbackMessages = {
    401: 'Your session expired. Please sign in again.',
    403: 'You do not have permission to perform this action.',
    429: 'Too many requests. Please wait a moment and try again.',
  };
  const fallback = fallbackMessages[response.status] ?? `Request failed with status ${response.status}.`;

  try {
    const payload = await response.json();
    return payload.detail || payload.title || fallback;
  } catch {
    return fallback;
  }
}

async function apiFetch(path, { token, onUnauthorized, ...options } = {}) {
  const headers = new Headers(options.headers);
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  const response = await fetch(`${apiBasePath}${path}`, {
    ...options,
    headers,
  });

  if (!response.ok) {
    const message = await readApiError(response);
    if (response.status === 401) {
      onUnauthorized?.(message);
    }

    throw new ApiError(message, response.status);
  }

  if (response.status === 204) {
    return null;
  }

  return response.json();
}

function normalizeAuthPayload(payload) {
  if (!payload?.accessToken || !payload?.user) {
    return null;
  }

  const expiresAt = payload.expiresAt
    ?? (payload.expiresInSeconds
      ? new Date(Date.now() + payload.expiresInSeconds * 1000).toISOString()
      : null);

  return {
    ...payload,
    expiresAt,
  };
}

function isAuthExpired(auth) {
  return Boolean(auth?.expiresAt) && Number.isFinite(Date.parse(auth.expiresAt)) && Date.parse(auth.expiresAt) <= Date.now();
}

export default function App() {
  const [initialAuthSession] = useState(() => readStoredAuthSession());
  const [auth, setAuth] = useState(initialAuthSession.auth);
  const [authNotice, setAuthNotice] = useState(initialAuthSession.notice);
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
    const normalizedAuth = normalizeAuthPayload(nextAuth);
    if (!normalizedAuth) {
      setAuthNotice('Authentication response was invalid. Please try again.');
      return;
    }

    writeStoredAuthToken(normalizedAuth);
    setAuth(normalizedAuth);
    setAuthNotice('');
  }, []);

  const endAuthenticatedSession = useCallback((message = '') => {
    removeStoredAuthToken();
    setAuth(null);
    setDatasets([]);
    setSelectedDatasetId(null);
    setDatasetsError('');
    setActivePage('datasets');
    setAuthNotice(message);
  }, []);

  const handleLogout = useCallback(() => {
    endAuthenticatedSession('');
  }, [endAuthenticatedSession]);

  const handleSessionExpired = useCallback((message = 'Your session expired. Please sign in again.') => {
    endAuthenticatedSession(message);
  }, [endAuthenticatedSession]);

  const refreshAuthSession = useCallback(async () => {
    if (!auth?.accessToken) {
      return;
    }

    try {
      const refreshedAuth = await apiFetch('/auth/refresh', {
        method: 'POST',
        token: auth.accessToken,
        onUnauthorized: handleSessionExpired,
      });
      handleAuth(refreshedAuth);
    } catch (error) {
      if (error.status === 401) {
        return;
      }

      handleSessionExpired('Session could not be renewed. Please sign in again.');
    }
  }, [auth?.accessToken, handleAuth, handleSessionExpired]);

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
      const result = await apiFetch('/datasets', {
        token: auth.accessToken,
        onUnauthorized: handleSessionExpired,
      });
      setDatasets(result);
      setSelectedDatasetId((current) => {
        if (current && result.some((dataset) => dataset.id === current)) {
          return current;
        }

        return result[0]?.id ?? null;
      });
    } catch (error) {
      if (error.status === 401) {
        return;
      }

      setDatasetsError(error.message);
    } finally {
      setDatasetsLoading(false);
    }
  }, [auth?.accessToken, handleSessionExpired]);

  useEffect(() => {
    loadDatasets();
  }, [loadDatasets]);

  useEffect(() => {
    if (!auth?.expiresAt) {
      return undefined;
    }

    const millisecondsUntilExpiry = Date.parse(auth.expiresAt) - Date.now();
    if (!Number.isFinite(millisecondsUntilExpiry)) {
      return undefined;
    }

    if (millisecondsUntilExpiry <= 0) {
      handleSessionExpired();
      return undefined;
    }

    const timeoutId = window.setTimeout(() => {
      refreshAuthSession();
    }, Math.min(
      Math.max(0, millisecondsUntilExpiry - tokenRefreshLeadTimeMilliseconds),
      maxBrowserTimeoutMilliseconds,
    ));

    return () => window.clearTimeout(timeoutId);
  }, [auth?.expiresAt, handleSessionExpired, refreshAuthSession]);

  if (!auth) {
    return <AuthPage notice={authNotice} onAuthenticated={handleAuth} />;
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
            onSessionExpired={handleSessionExpired}
          />
        )}
        {activePage === 'analytics' && (
          <AnalyticsPage
            token={auth.accessToken}
            selectedDataset={selectedDataset}
            processingSettings={processingSettings}
            onSessionExpired={handleSessionExpired}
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

function AuthPage({ notice, onAuthenticated }) {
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
          {notice && !error && <div className="alert alert-info py-2">{notice}</div>}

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
  onSessionExpired,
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
        onUnauthorized: onSessionExpired,
      });
      await onRefresh();
      setSelectedFile(null);
      if (fileInputRef.current) {
        fileInputRef.current.value = '';
      }
    } catch (uploadFailure) {
      if (uploadFailure.status === 401) {
        return;
      }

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
        onUnauthorized: onSessionExpired,
      });
      await onRefresh();
    } catch (deleteFailure) {
      if (deleteFailure.status === 401) {
        return;
      }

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

function AnalyticsPage({ token, selectedDataset, processingSettings, onSessionExpired }) {
  const [chartType, setChartType] = useState(processingSettings.chartType);
  const [nullHandlingMode, setNullHandlingMode] = useState(processingSettings.nullHandlingMode);
  const [normalizationMode, setNormalizationMode] = useState(processingSettings.normalizationMode);
  const [aggregationMethod, setAggregationMethod] = useState(processingSettings.aggregationMethod);
  const [binSize, setBinSize] = useState(processingSettings.binSize);
  const [chartRedrawIntervalSeconds, setChartRedrawIntervalSeconds] = useState(processingSettings.chartRedrawIntervalSeconds);
  const [streamingStrategy, setStreamingStrategy] = useState(processingSettings.streamingStrategy);
  const [xAxisColumn, setXAxisColumn] = useState('');
  const [selectedYAxisColumns, setSelectedYAxisColumns] = useState([]);
  const [categoryColumn, setCategoryColumn] = useState('');
  const [job, setJob] = useState(createEmptyJobState());
  const [isStreaming, setIsStreaming] = useState(false);
  const [displayProgressPercent, setDisplayProgressPercent] = useState(0);
  const [visiblePointRange, setVisiblePointRange] = useState({ start: 0, end: 0 });
  const [renderedVisualization, setRenderedVisualization] = useState(null);
  const streamAbortRef = useRef(null);
  const rangeTouchedRef = useRef(false);

  const columns = selectedDataset?.columns ?? [];
  const numericColumns = useMemo(
    () => columns.filter((column) => column.type === 'Number'),
    [columns],
  );
  const categoryColumns = useMemo(
    () => columns.filter((column) => column.type !== 'Number' && column.type !== 'Unknown'),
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
    selectedYAxisColumns,
  });
  const canRunVisualization = !validationMessage && !isStreaming;
  const receivedPoints = useMemo(() => dedupeChartPoints(job.points), [job.points]);
  const receivedPointCount = receivedPoints.length;
  const orderedPoints = useMemo(() => normalizeChartPoints(receivedPoints), [receivedPoints]);
  const totalPointCount = orderedPoints.length;
  const effectiveVisiblePointRange = totalPointCount > 0 && visiblePointRange.end === 0
    ? { start: 0, end: totalPointCount }
    : visiblePointRange;
  const visiblePoints = useMemo(
    () => orderedPoints.slice(effectiveVisiblePointRange.start, effectiveVisiblePointRange.end),
    [orderedPoints, effectiveVisiblePointRange],
  );
  const renderedChartType = renderedVisualization?.chartType ?? defaultProcessingSettings.chartType;
  const renderedYAxisColumns = renderedVisualization?.yAxisColumns ?? ['Value'];
  const renderedChartRedrawIntervalSeconds = renderedVisualization?.chartRedrawIntervalSeconds
    ?? defaultProcessingSettings.chartRedrawIntervalSeconds;

  function resetVisualizationState() {
    setJob(createEmptyJobState());
    setDisplayProgressPercent(0);
    setVisiblePointRange({ start: 0, end: 0 });
    setRenderedVisualization(null);
  }

  useEffect(() => {
    if (isStreaming) {
      return;
    }

    setChartType(processingSettings.chartType);
    setNullHandlingMode(processingSettings.nullHandlingMode);
    setNormalizationMode(processingSettings.normalizationMode);
    setAggregationMethod(processingSettings.aggregationMethod);
    setBinSize(processingSettings.binSize);
    setChartRedrawIntervalSeconds(processingSettings.chartRedrawIntervalSeconds);
    setStreamingStrategy(processingSettings.streamingStrategy);
  }, [processingSettings]);

  useEffect(() => {
    if (!selectedDataset) {
      const nextSelection = getInitialAnalyticsSelection(null);
      setXAxisColumn(nextSelection.xAxisColumn);
      setSelectedYAxisColumns(nextSelection.selectedYAxisColumns);
      setCategoryColumn(nextSelection.categoryColumn);
      resetVisualizationState();
      return;
    }

    const nextSelection = getInitialAnalyticsSelection(selectedDataset);

    setXAxisColumn(nextSelection.xAxisColumn);
    setSelectedYAxisColumns(nextSelection.selectedYAxisColumns);
    setCategoryColumn(nextSelection.categoryColumn);
    resetVisualizationState();
  }, [selectedDataset?.id]);

  // The backend reports real job progress in chunks. The UI eases the displayed
  // value one percent at a time so the progress bar feels continuous without
  // lying about the final 100% completion event.
  useEffect(() => {
    const targetProgress = Math.max(0, Math.min(100, Number(job.progressPercent) || 0));
    if (displayProgressPercent >= targetProgress) {
      if (displayProgressPercent > targetProgress && job.status === 'Idle') {
        setDisplayProgressPercent(targetProgress);
      }

      return undefined;
    }

    const timeoutId = window.setTimeout(() => {
      setDisplayProgressPercent((current) => {
        if (current >= targetProgress) {
          return targetProgress;
        }

        return Math.min(targetProgress, current + 1);
      });
    }, 35);

    return () => window.clearTimeout(timeoutId);
  }, [displayProgressPercent, job.progressPercent, job.status]);

  useEffect(() => {
    setVisiblePointRange((current) => {
      if (totalPointCount === 0) {
        rangeTouchedRef.current = false;
        return { start: 0, end: 0 };
      }

      if (!rangeTouchedRef.current || current.end === 0) {
        return { start: 0, end: totalPointCount };
      }

      const start = Math.min(current.start, Math.max(0, totalPointCount - 1));
      const end = Math.min(Math.max(current.end, start + 1), totalPointCount);
      return { start, end };
    });
  }, [totalPointCount]);

  function updateVisibleRangeStart(value) {
    rangeTouchedRef.current = true;
    setVisiblePointRange((current) => {
      const nextStart = Math.min(Math.max(0, value - 1), Math.max(0, current.end - 1));
      return { ...current, start: nextStart };
    });
  }

  function updateVisibleRangeEnd(value) {
    rangeTouchedRef.current = true;
    setVisiblePointRange((current) => {
      const nextEnd = Math.max(Math.min(value, totalPointCount), current.start + 1);
      return { ...current, end: nextEnd };
    });
  }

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
    rangeTouchedRef.current = false;
    setIsStreaming(true);
    setDisplayProgressPercent(0);
    setVisiblePointRange({ start: 0, end: 0 });
    setRenderedVisualization({
      chartType,
      yAxisColumns: selectedYAxisColumns.length > 0 ? [...selectedYAxisColumns] : ['Value'],
      chartRedrawIntervalSeconds: Number(chartRedrawIntervalSeconds) || defaultProcessingSettings.chartRedrawIntervalSeconds,
    });
    setJob(createRunningJobState(selectedDataset.recordCount));

    try {
      const created = await apiFetch('/visualizations', {
        method: 'POST',
        token,
        onUnauthorized: onSessionExpired,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(buildVisualizationRequest(selectedDataset, {
          nullHandlingMode,
          normalizationMode,
          aggregationMethod,
          binSize,
          xAxisColumn,
          selectedYAxisColumns,
          categoryColumn,
          chartType,
          streamingStrategy,
        })),
      });

      setJob((current) => ({
        ...current,
        jobId: created.jobId,
        status: created.status,
        stage: 'Queued',
      }));

      await readVisualizationStream(
        created.streamUrl,
        token,
        abortController.signal,
        (streamEvent) => {
          setJob((current) => applyStreamEvent(current, streamEvent));
        },
        onSessionExpired,
      );
    } catch (error) {
      if (abortController.signal.aborted) {
        return;
      }

      if (error.status === 401) {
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
        onUnauthorized: onSessionExpired,
      });
    } catch (error) {
      if (error.status === 401) {
        return;
      }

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
        <div className="toolbar-panel-inner p-4">
          <label className="form-label fw-semibold" htmlFor="chartType">Chart Type</label>
          <select
            id="chartType"
            className="form-select form-select-sm mb-4"
            value={chartType}
            onChange={(event) => setChartType(event.target.value)}
          >
            <option value="scatter">Scatter Plot</option>
            <option value="bar">Bar Chart</option>
            <option value="line">Line Chart</option>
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
          <div className="form-text mb-3">Usually a date, time, or category column.</div>

          <div className="d-flex justify-content-between align-items-center mb-2">
            <h2 className="h6 mb-0">Y-Axis Metric Series</h2>
            <span className="badge text-bg-light border">{selectedYAxisColumns.length} selected</span>
          </div>
          {!hasNumericColumns && <div className="text-secondary small mb-4">No numeric columns available.</div>}
          {numericColumns.map((column) => (
            <div className="form-check mb-2" key={column.name}>
              <input
                className="form-check-input"
                type="checkbox"
                id={`metric-${column.name}`}
                checked={selectedYAxisColumns.includes(column.name)}
                onChange={(event) => {
                  setSelectedYAxisColumns((current) => toggleMetricColumn(current, column.name, event.target.checked));
                }}
                disabled={isStreaming}
              />
              <label className="form-check-label" htmlFor={`metric-${column.name}`}>
                {column.name}
              </label>
            </div>
          ))}

          <label className="form-label fw-semibold mt-3" htmlFor="categoryColumn">Split Series By</label>
          <select
            id="categoryColumn"
            className="form-select form-select-sm mb-4"
            value={categoryColumn}
            onChange={(event) => setCategoryColumn(event.target.value)}
            disabled={!selectedDataset || categoryColumns.length === 0 || isStreaming}
          >
            <option value="">No category grouping</option>
            {categoryColumns.map((column) => (
              <option key={column.name} value={column.name}>{column.name}</option>
            ))}
          </select>

          <h2 className="h6 mb-3">Preprocessing</h2>
          <label className="form-label fw-semibold" htmlFor="nullHandlingMode">Missing Values</label>
          <select
            id="nullHandlingMode"
            className="form-select form-select-sm mb-3"
            value={nullHandlingMode}
            onChange={(event) => setNullHandlingMode(event.target.value)}
            disabled={isStreaming}
          >
            <option value="Drop">Drop records with missing values</option>
            <option value="FillWithMean">Fill numeric gaps with mean</option>
            <option value="Interpolate">Interpolate numeric gaps</option>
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

          <label className="form-label fw-semibold" htmlFor="aggregationMethod">Aggregation Method</label>
          <select
            id="aggregationMethod"
            className="form-select form-select-sm mb-3"
            value={aggregationMethod}
            onChange={(event) => setAggregationMethod(event.target.value)}
            disabled={isStreaming}
          >
            <option value="Average">Average</option>
            <option value="Sum">Sum</option>
            <option value="Min">Minimum</option>
            <option value="Max">Maximum</option>
            <option value="Count">Count</option>
            <option value="Median">Median</option>
          </select>

          <label className="form-label fw-semibold" htmlFor="binSize">Records per Aggregation Bin</label>
          <input
            id="binSize"
            className="form-control form-control-sm"
            type="number"
            min="1"
            value={binSize}
            onChange={(event) => setBinSize(event.target.value)}
            disabled={isStreaming}
          />
          <div className="form-text mb-4">Use 1 to keep every record; larger values reduce dense datasets.</div>

          <label className="form-label fw-semibold" htmlFor="chartRedrawIntervalSeconds">Chart Redraw Interval</label>
          <input
            id="chartRedrawIntervalSeconds"
            className="form-control form-control-sm"
            type="number"
            min="0.25"
            step="0.25"
            value={chartRedrawIntervalSeconds}
            onChange={(event) => setChartRedrawIntervalSeconds(event.target.value)}
            disabled={isStreaming}
          />
          <div className="form-text mb-4">Redraw the chart at most once per this many seconds while streaming.</div>

          <label className="form-label fw-semibold" htmlFor="streamingStrategy">Streaming Strategy</label>
          <select
            id="streamingStrategy"
            className="form-select form-select-sm mb-4"
            value={streamingStrategy}
            onChange={(event) => setStreamingStrategy(event.target.value)}
            disabled={isStreaming}
          >
            <option value="OverviewFirst">Overview first, then details</option>
            <option value="Chronological">Chronological order</option>
          </select>

          <hr />

          <div className="toolbar-actions d-grid gap-2">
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
              className={isStreaming ? 'btn btn-outline-danger btn-sm' : 'btn btn-outline-secondary btn-sm'}
              onClick={cancelVisualization}
              disabled={!isStreaming && job.status !== 'Running' && job.status !== 'Queued'}
            >
              {isStreaming ? 'Stop Visualization' : 'Cancel Job'}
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
                  {formatJobStage(job.stage)}
                </div>
              </div>
              <div className="small text-secondary text-end">
                {job.jobId ? `Job ${job.jobId.slice(0, 8)}` : 'No active job'}
              </div>
            </div>
            <div className="progress" role="progressbar" aria-label="Visualization progress" aria-valuenow={displayProgressPercent} aria-valuemin="0" aria-valuemax="100">
              <div className="progress-bar bg-dark" style={{ width: `${displayProgressPercent}%` }}>
                {displayProgressPercent}%
              </div>
            </div>
            <div className="d-flex flex-wrap justify-content-between gap-2 small text-secondary mt-2">
              <span>{receivedPointCount.toLocaleString()} points streamed</span>
              <span>{getJobStatusHint(job.status)}</span>
            </div>
          </div>
        </div>

        <div className="card border-0 shadow-sm mb-4">
          <div className="card-body">
            <div className="chart-shell">
              {totalPointCount > 0 && (
                <DatasetChart
                  chartType={renderedChartType}
                  points={visiblePoints}
                  yAxisColumns={renderedYAxisColumns}
                  isStreaming={isStreaming}
                  redrawIntervalSeconds={renderedChartRedrawIntervalSeconds}
                />
              )}
              {totalPointCount === 0 && (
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

        {totalPointCount > 0 && (
          <div className="card border-0 shadow-sm">
            <div className="card-body">
              <div className="d-flex justify-content-between align-items-center mb-3">
                <h3 className="h6 mb-0">Streamed Data Range</h3>
                <span className="small text-secondary">
                  Showing {visiblePoints.length.toLocaleString()} of {totalPointCount.toLocaleString()} chart points
                </span>
              </div>
              <div className="dual-range">
                <input
                  className="form-range range-dark"
                  type="range"
                  min="1"
                  max={Math.max(1, totalPointCount)}
                  value={effectiveVisiblePointRange.start + 1}
                  onChange={(event) => updateVisibleRangeStart(Number(event.target.value))}
                  aria-label="Visible streamed data range start"
                />
                <input
                  className="form-range range-dark"
                  type="range"
                  min="1"
                  max={Math.max(1, totalPointCount)}
                  value={effectiveVisiblePointRange.end}
                  onChange={(event) => updateVisibleRangeEnd(Number(event.target.value))}
                  aria-label="Visible streamed data range end"
                />
              </div>
              <div className="d-flex justify-content-between small text-secondary">
                <span>{formatChartAxisValue(visiblePoints[0]?.x) ?? 'Start'}</span>
                <span>{formatChartAxisValue(visiblePoints[visiblePoints.length - 1]?.x) ?? 'End'}</span>
              </div>
            </div>
          </div>
        )}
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

function DatasetChart({ chartType, points, yAxisColumns, isStreaming, redrawIntervalSeconds }) {
  const chartRef = useRef(null);
  const renderedPoints = useThrottledChartPoints(points, isStreaming, redrawIntervalSeconds);
  const xAxisKind = useMemo(() => inferXAxisKind(renderedPoints), [renderedPoints]);
  const series = useMemo(
    () => buildChartSeries(renderedPoints, yAxisColumns, chartType, xAxisKind),
    [chartType, renderedPoints, yAxisColumns, xAxisKind],
  );

  useEffect(() => {
    if (!chartRef.current) {
      return undefined;
    }

    let chart;
    let isDisposed = false;

    // ECharts is loaded only when a chart is actually rendered. This keeps the
    // initial Datasets/Auth experience lighter and creates a separate Vite chunk.
    import('./charts/echartsRuntime.js').then(({ initChart }) => {
      if (isDisposed || !chartRef.current) {
        return;
      }

      chart = initChart(chartRef.current);
      chart.setOption({
        animationDuration: 180,
        animationDurationUpdate: 180,
        animationEasingUpdate: 'linear',
        tooltip: {
          trigger: 'axis',
          valueFormatter: formatChartNumber,
        },
        legend: {
          type: 'scroll',
          bottom: 0,
          left: 48,
          right: 24,
          itemGap: 12,
          pageIconSize: 10,
          formatter: formatChartLegendLabel,
          textStyle: {
            width: 120,
            overflow: 'truncate',
          },
        },
        grid: { left: 48, right: 24, top: 24, bottom: 48 },
        xAxis: {
          type: xAxisKind,
          boundaryGap: chartType === 'bar',
          ...(xAxisKind === 'category' ? { data: renderedPoints.map((point) => formatChartAxisValue(point.x)) } : {}),
          axisLabel: {
            formatter: formatChartAxisValue,
          },
        },
        yAxis: {
          type: 'value',
          axisLabel: {
            formatter: formatChartNumber,
          },
          splitLine: { lineStyle: { type: 'dashed' } },
        },
        series,
      });
    });

    const handleResize = () => chart?.resize();
    window.addEventListener('resize', handleResize);

    return () => {
      isDisposed = true;
      window.removeEventListener('resize', handleResize);
      chart?.dispose();
    };
  }, [chartType, renderedPoints, series, xAxisKind]);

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
            <label htmlFor="settingsBinSize" className="form-label fw-semibold">Records per Aggregation Bin</label>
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
            <h3 className="h6">Missing Values</h3>
            <p className="text-secondary small">Define how the system handles missing or incomplete data during processing.</p>

            <div className="vstack gap-3">
              <NullHandlingOption
                id="drop"
                title="Drop records with missing values"
                description="Remove all records containing null values from the dataset."
                value="Drop"
                checked={draft.nullHandlingMode === 'Drop'}
                onChange={(value) => updateDraft('nullHandlingMode', value)}
              />
              <NullHandlingOption
                id="mean"
                title="Fill numeric gaps with mean"
                description="Replace null numeric values with the calculated column mean."
                value="FillWithMean"
                checked={draft.nullHandlingMode === 'FillWithMean'}
                onChange={(value) => updateDraft('nullHandlingMode', value)}
              />
              <NullHandlingOption
                id="interpolate"
                title="Interpolate numeric gaps"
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
                <label className="form-label fw-semibold" htmlFor="settingsAggregationMethod">Aggregation Method</label>
                <select
                  id="settingsAggregationMethod"
                  className="form-select"
                  value={draft.aggregationMethod}
                  onChange={(event) => updateDraft('aggregationMethod', event.target.value)}
                >
                  <option value="Average">Average</option>
                  <option value="Sum">Sum</option>
                  <option value="Min">Minimum</option>
                  <option value="Max">Maximum</option>
                  <option value="Count">Count</option>
                  <option value="Median">Median</option>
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
                  <option value="scatter">Scatter Plot</option>
                  <option value="bar">Bar Chart</option>
                  <option value="line">Line Chart</option>
                </select>
              </div>
            </div>
          </div>
        </div>

        <div className="card border-0 shadow-sm">
          <div className="card-body p-4">
            <h3 className="h6">Streaming Experience</h3>
            <p className="text-secondary small">
              Tune how streamed chart points appear while the backend job is still running.
            </p>
            <div className="row g-3">
              <div className="col-md-6">
                <label className="form-label fw-semibold" htmlFor="settingsChartRedrawIntervalSeconds">Chart Redraw Interval</label>
                <input
                  id="settingsChartRedrawIntervalSeconds"
                  className="form-control"
                  type="number"
                  min="0.25"
                  step="0.25"
                  value={draft.chartRedrawIntervalSeconds}
                  onChange={(event) => updateDraft('chartRedrawIntervalSeconds', Number(event.target.value))}
                />
                <div className="form-text">Maximum chart redraw frequency during streaming, in seconds.</div>
              </div>
              <div className="col-md-6">
                <label className="form-label fw-semibold" htmlFor="settingsStreamingStrategy">Streaming Strategy</label>
                <select
                  id="settingsStreamingStrategy"
                  className="form-select"
                  value={draft.streamingStrategy}
                  onChange={(event) => updateDraft('streamingStrategy', event.target.value)}
                >
                  <option value="OverviewFirst">Overview first, then details</option>
                  <option value="Chronological">Chronological order</option>
                </select>
                <div className="form-text">Overview-first streams the chart outline before filling intermediate points.</div>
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

function formatChartAxisValue(value) {
  if (value === null || value === undefined || value === '') {
    return null;
  }

  const text = String(value);
  const number = Number(text);
  if (Number.isFinite(number)) {
    return formatChartNumber(number);
  }

  const date = parseChartDate(text);
  if (!date) {
    return text;
  }

  return new Intl.DateTimeFormat('en', {
    month: 'short',
    day: 'numeric',
  }).format(date);
}

function formatChartLegendLabel(name) {
  const text = String(name);
  const parts = splitSeriesName(text);
  if (parts.length !== 2) {
    return text;
  }

  const [category, metric] = parts;
  return `${metric} / ${category}`;
}

function splitSeriesName(name) {
  return String(name).split(/\s+(?:·|Â·)\s+/);
}

function formatChartNumber(value) {
  const number = Number(value);
  if (!Number.isFinite(number)) {
    return value;
  }

  return new Intl.NumberFormat('en', {
    maximumFractionDigits: 2,
  }).format(number);
}

function useThrottledChartPoints(points, isStreaming, redrawIntervalSeconds) {
  const [renderedPoints, setRenderedPoints] = useState(points);
  const lastRenderAtRef = useRef(0);
  const timeoutRef = useRef(null);
  const redrawIntervalMilliseconds = getChartRedrawIntervalMilliseconds(redrawIntervalSeconds);

  // Streaming can deliver many point events quickly. Rendering every event makes
  // the chart look unstable, so only the ECharts input is throttled; the raw point
  // buffer and progress state still update as events arrive.
  useEffect(() => {
    if (timeoutRef.current) {
      window.clearTimeout(timeoutRef.current);
      timeoutRef.current = null;
    }

    if (!isStreaming) {
      lastRenderAtRef.current = Date.now();
      setRenderedPoints(points);
      return undefined;
    }

    const now = Date.now();
    const elapsed = now - lastRenderAtRef.current;
    if (lastRenderAtRef.current === 0 || elapsed >= redrawIntervalMilliseconds) {
      lastRenderAtRef.current = now;
      setRenderedPoints(points);
      return undefined;
    }

    timeoutRef.current = window.setTimeout(() => {
      lastRenderAtRef.current = Date.now();
      setRenderedPoints(points);
      timeoutRef.current = null;
    }, redrawIntervalMilliseconds - elapsed);

    return () => {
      if (timeoutRef.current) {
        window.clearTimeout(timeoutRef.current);
        timeoutRef.current = null;
      }
    };
  }, [isStreaming, points, redrawIntervalMilliseconds]);

  return renderedPoints;
}

function getChartRedrawIntervalMilliseconds(redrawIntervalSeconds) {
  return Math.max(
    250,
    (Number(redrawIntervalSeconds) || defaultProcessingSettings.chartRedrawIntervalSeconds) * 1000,
  );
}

function inferXAxisKind(points) {
  const values = points
    .map((point) => point.x)
    .filter((value) => value !== null && value !== undefined && value !== '');

  if (values.length === 0) {
    return 'category';
  }

  return values.every((value) => Number.isFinite(Number(value))) ? 'value' : 'category';
}

function parseChartDate(value) {
  if (value instanceof Date) {
    return Number.isNaN(value.getTime()) ? null : value;
  }

  if (typeof value !== 'string') {
    return null;
  }

  const dayFirstMatch = value.match(/^(\d{2})\/(\d{2})\/(\d{4})(?:\s|$)/);
  if (dayFirstMatch) {
    const [, day, month, year] = dayFirstMatch;
    return new Date(Date.UTC(Number(year), Number(month) - 1, Number(day)));
  }

  const isoDateMatch = value.match(/^(\d{4})-(\d{2})-(\d{2})(?:T|\s|$)/);
  if (isoDateMatch) {
    const [, year, month, day] = isoDateMatch;
    return new Date(Date.UTC(Number(year), Number(month) - 1, Number(day)));
  }

  return null;
}

function normalizeChartPoints(points) {
  // Overview-first streaming sends coarse points before filling the gaps. The
  // chart itself is sorted by X so the user sees a stable analytical view rather
  // than the transport order used by the backend.
  return dedupeChartPoints(points)
    .map((point, index) => ({ point, index }))
    .sort((left, right) => compareChartPoints(left, right))
    .map((entry) => entry.point);
}

function dedupeChartPoints(points) {
  const uniquePoints = new Map();

  // Replayed streams and overview-first refinement may repeat equivalent points.
  // The last occurrence wins so updated backend values replace older ones.
  points.forEach((point, index) => {
    uniquePoints.set(getChartPointIdentity(point), { point, index });
  });

  return [...uniquePoints.values()]
    .map((entry) => entry.point);
}

function getChartPointIdentity(point) {
  const seriesValues = Object.entries(point.seriesValues ?? {})
    .sort(([leftName], [rightName]) => leftName.localeCompare(rightName))
    .map(([name, value]) => `${name}:${value ?? ''}`)
    .join('|');

  return `${point.x ?? ''}\u001f${point.y ?? ''}\u001f${seriesValues}`;
}

function compareChartPoints(left, right) {
  const leftSortValue = getSortableXAxisValue(left.point.x);
  const rightSortValue = getSortableXAxisValue(right.point.x);

  if (leftSortValue.Kind !== rightSortValue.Kind) {
    return leftSortValue.Kind.localeCompare(rightSortValue.Kind);
  }

  if (leftSortValue.Value < rightSortValue.Value) {
    return -1;
  }

  if (leftSortValue.Value > rightSortValue.Value) {
    return 1;
  }

  return left.index - right.index;
}

function getSortableXAxisValue(value) {
  const date = parseChartDate(value);
  if (date) {
    return { Kind: 'date', Value: date.getTime() };
  }

  const number = Number(value);
  if (Number.isFinite(number) && value !== null && value !== '') {
    return { Kind: 'number', Value: number };
  }

  return { Kind: 'text', Value: String(value ?? '') };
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
  selectedYAxisColumns,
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

  if (!xAxisColumn || selectedYAxisColumns.length === 0) {
    return 'Select an x-axis column and at least one metric series.';
  }

  return '';
}

function toggleMetricColumn(current, columnName, isSelected) {
  if (isSelected) {
    return current.includes(columnName) ? current : [...current, columnName];
  }

  return current.filter((column) => column !== columnName);
}

function buildChartSeries(points, fallbackColumns, chartType, xAxisKind = 'category') {
  const seriesNames = new Set();
  for (const point of points) {
    for (const name of Object.keys(point.seriesValues ?? {})) {
      seriesNames.add(name);
    }
  }

  if (seriesNames.size === 0) {
    for (const column of fallbackColumns) {
      seriesNames.add(column);
    }
  }

  const names = [...seriesNames];
  const metricBuckets = createMetricBuckets(names);

  return names.map((seriesName) => {
    const color = getSeriesColor(seriesName, metricBuckets);

    return {
      name: seriesName,
      type: chartType,
      showSymbol: true,
      symbolSize: 6,
      itemStyle: { color },
      lineStyle: { color },
      data: points.map((point) => {
        const yValue = point.seriesValues?.[seriesName] ?? point.y ?? null;
        if (xAxisKind !== 'value') {
          return yValue;
        }

        const xValue = Number(point.x);
        return Number.isFinite(xValue) ? [xValue, yValue] : [null, yValue];
      }),
    };
  });
}

function createMetricBuckets(seriesNames) {
  const buckets = new Map();
  for (const seriesName of seriesNames) {
    const metric = getMetricName(seriesName);
    buckets.set(metric, [...(buckets.get(metric) ?? []), seriesName]);
  }

  return buckets;
}

function getMetricName(seriesName) {
  const parts = splitSeriesName(seriesName);
  if (parts.length === 2) {
    return parts[1].toLowerCase();
  }

  return String(seriesName).toLowerCase();
}

function getSeriesColor(seriesName, metricBuckets) {
  const metric = getMetricName(seriesName);
  const palette = getMetricPalette(metric);
  const bucket = metricBuckets.get(metric) ?? [seriesName];
  const shadeIndex = Math.max(0, bucket.indexOf(seriesName));

  return palette[shadeIndex % palette.length];
}

function getMetricPalette(metric) {
  if (metric.includes('revenue')) {
    return ['#0d6efd', '#2f80ed', '#5a9bff', '#86b7fe', '#0a58ca', '#6ea8fe'];
  }

  if (metric.includes('cost')) {
    return ['#00b894', '#20c997', '#52d6b3', '#087f5b', '#38d9a9', '#63e6be'];
  }

  if (metric.includes('order')) {
    return ['#7952b3', '#9775fa', '#b197fc', '#6741d9', '#845ef7', '#d0bfff'];
  }

  if (metric.includes('conversion')) {
    return ['#fd7e14', '#ff922b', '#ffa94d', '#e8590c', '#ffc078', '#f76707'];
  }

  return ['#495057', '#6c757d', '#868e96', '#adb5bd', '#343a40', '#ced4da'];
}

function formatJobStage(stage) {
  const labels = {
    NotStarted: 'Ready to run',
    Queued: 'Waiting for processing',
    Preparing: 'Preparing dataset',
    ComputingMeans: 'Computing missing value statistics',
    ComputingNormalization: 'Computing normalization statistics',
    StreamingPoints: 'Streaming visualization data',
    Completed: 'Visualization completed',
    Failed: 'Visualization failed',
    Canceled: 'Visualization canceled',
    Interrupted: 'Visualization interrupted',
  };

  if (!stage) {
    return 'Preparing visualization';
  }

  return labels[stage] ?? splitPascalCase(stage);
}

function splitPascalCase(value) {
  return String(value)
    .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
    .replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2');
}

function getJobStatusHint(status) {
  if (status === 'Running') {
    return 'Receiving streamed updates';
  }

  if (status === 'Completed') {
    return 'Stream completed';
  }

  if (status === 'Failed') {
    return 'Review the error message and retry';
  }

  if (status === 'Canceled') {
    return 'Run again when ready';
  }

  if (status === 'Queued') {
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

async function readVisualizationStream(streamUrl, token, signal, onEvent, onUnauthorized) {
  const response = await fetch(new URL(streamUrl, apiBaseUrl), {
    headers: {
      Authorization: `Bearer ${token}`,
      Accept: 'application/x-ndjson',
    },
    signal,
  });

  if (!response.ok) {
    const message = await readApiError(response);
    if (response.status === 401) {
      onUnauthorized?.(message);
    }

    throw new ApiError(message, response.status);
  }

  if (!response.body) {
    throw new Error('Visualization stream response body is not available.');
  }

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';

  // The endpoint returns newline-delimited JSON. Chunks do not necessarily align
  // with line boundaries, so incomplete JSON is kept in `buffer` until the next
  // network chunk arrives.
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
