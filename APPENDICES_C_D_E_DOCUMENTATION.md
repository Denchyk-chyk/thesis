# Додатки В, Г, Д. Документація API, правил обробки даних і тестування

## Додаток В. API contract BDFleVi

Базова адреса локального backend API:

```text
http://localhost:5255
```

Поточний versioned prefix:

```text
/api/v1
```

Усі захищені endpoint-и потребують JWT:

```http
Authorization: Bearer <accessToken>
```

### Auth

#### POST `/api/v1/auth/register`

Реєстрація користувача.

```json
{
  "email": "user@example.com",
  "password": "Password123!",
  "displayName": "Test User"
}
```

Повертає access token і дані користувача.

#### POST `/api/v1/auth/login`

Вхід користувача.

```json
{
  "email": "user@example.com",
  "password": "Password123!"
}
```

#### POST `/api/v1/auth/refresh`

Оновлення access token для авторизованого користувача.

### Datasets

#### POST `/api/v1/datasets`

Завантаження CSV або JSON dataset через `multipart/form-data`.

Обмеження MVP:

- CSV або JSON;
- максимальний розмір файлу — 100 MB;
- dataset прив’язується до authenticated user;
- parsed records зберігаються в MongoDB.

Успішна відповідь:

```json
{
  "datasetId": "dataset-id",
  "fileName": "sample.csv",
  "recordCount": 100000,
  "columns": [
    {
      "name": "revenue",
      "type": "Number",
      "hasMissingValues": false
    }
  ]
}
```

#### GET `/api/v1/datasets`

Повертає список dataset поточного користувача.

#### GET `/api/v1/datasets/{datasetId}`

Повертає metadata одного dataset. Якщо dataset належить іншому користувачу, API повертає `403 Forbidden`.

#### DELETE `/api/v1/datasets/{datasetId}`

Видаляє dataset metadata, parsed records і raw file.

### Visualization Jobs

#### POST `/api/v1/visualizations`

Створює visualization job і запускає серверну обробку.

```json
{
  "datasetId": "dataset-id",
  "options": {
    "nullHandlingMode": "FillWithMean",
    "normalizationMode": "MinMax",
    "binSize": 500,
    "xAxisColumn": "timestamp",
    "yAxisColumn": "revenue",
    "yAxisColumns": ["revenue", "cost"],
    "categoryColumn": "region",
    "chartType": "line",
    "streamingStrategy": "OverviewFirst",
    "filters": []
  }
}
```

Відповідь:

```json
{
  "jobId": "job-id",
  "status": "Queued",
  "streamUrl": "/api/v1/visualizations/job-id/stream"
}
```

#### GET `/api/v1/visualizations/{jobId}`

Повертає snapshot стану job.

#### GET `/api/v1/visualizations/{jobId}/stream`

Повертає NDJSON stream. Кожен рядок — окрема подія:

```text
created
progress
point
completed
error
canceled
```

Приклад `point` event:

```json
{
  "type": "point",
  "jobId": "job-id",
  "status": "Running",
  "stage": "StreamingPoints",
  "progressPercent": 82,
  "processedRecords": 50000,
  "totalRecords": 100000,
  "point": {
    "x": "2026-01-01T00:00:00Z",
    "y": 0.42
  },
  "metadata": null,
  "error": null
}
```

#### POST `/api/v1/visualizations/{jobId}/cancel`

Скасовує queued або running visualization job.

### Health

#### GET `/health`

Перевіряє доступність API і MongoDB.

```json
{
  "status": "Healthy",
  "service": "BDFleVi.Api"
}
```

## Додаток Г. Правила обробки даних

Перед візуалізацією dataset проходить серверний preprocessing pipeline.

```text
Filtering → Null handling → Normalization → Binned aggregation
```

### Numeric Values

Значення вважається числовим, якщо воно є числом або рядком, який можна перетворити на число в invariant culture.

Не вважаються числовими:

- `null`;
- порожній текст;
- boolean;
- object;
- array;
- некоректні numeric strings.

### Filtering

Фільтри комбінуються через логічне `AND`.

Підтримані numeric operators:

```text
eq, =, ==, ne, !=, gt, >, gte, >=, lt, <, lte, <=
```

Підтримані text operators:

```text
eq, =, ==, ne, !=, contains
```

Text comparison виконується case-insensitive.

### Null Handling

#### Drop

Видаляє records, які містять `null` значення.

#### FillWithMean

Заповнює пропущені numeric values середнім арифметичним відповідної колонки.

```text
mean = sum(valid numeric values) / count(valid numeric values)
```

Правила:

- у mean беруть участь лише валідні числа;
- non-null non-numeric values не змінюються;
- колонки без жодного числового значення не змінюються.

#### Interpolate

Заповнює пропуски між двома відомими numeric neighbors.

```text
y = y1 + ((i - i1) * (y2 - y1) / (i2 - i1))
```

Leading і trailing gaps не інтерполюються.

### Normalization

#### None

Дані не змінюються.

#### MinMax

Масштабує значення в діапазон `[0, 1]`.

```text
x' = (x - min) / (max - min)
```

Якщо `max == min`, усі valid numeric values стають `0`.

#### ZScore

Обчислює standard score.

```text
mean = sum(values) / count(values)
variance = sum((x - mean)^2) / count(values)
standardDeviation = sqrt(variance)
z = (x - mean) / standardDeviation
```

Використовується population standard deviation.

### Binned Aggregation

Binned aggregation зменшує кількість точок, які передаються у frontend.

```text
binIndex = recordIndex / binSize
```

X-axis значення bin — це X-axis першого record у bin.

Підтримані aggregation methods:

```text
Average
Sum
Min
Max
Count
Median
```

Median:

- якщо кількість значень непарна — середній елемент sorted list;
- якщо парна — середнє двох центральних значень.

Якщо `categoryColumn` задано, кожна категорія створює окрему series для кожної metric.

## Додаток Д. Testing Guide / Результати Тестування

Цей додаток містить команди запуску та короткі результати functional, integration і load testing.

### Functional e2e Tests

Файл:

```text
Frontend/e2e/functional.spec.js
```

Запуск:

```powershell
cd "C:\Users\denys\OneDrive\Документи\Thesis\Frontend"
npm.cmd run test:e2e -- e2e/functional.spec.js
```

Результат:

```text
5 passed
```

Перевіряється:

- register / sign in / sign out;
- upload dataset;
- delete dataset;
- grouped visualization;
- Settings → Analytics;
- readable error state.

### Backend Integration Tests

Файл:

```text
Backend/BDFleVi/Tests/BDFleVi.Tests/Integration/ApiIntegrationTests.cs
```

Запуск:

```powershell
cd "C:\Users\denys\OneDrive\Документи\Thesis"
dotnet test .\Backend\BDFleVi\Tests\BDFleVi.Tests\BDFleVi.Tests.csproj --filter FullyQualifiedName~Integration
```

Результат:

```text
5 passed
```

Перевіряється:

- health endpoint;
- register/login/refresh JWT;
- dataset upload/list/delete;
- MongoDB persistence;
- user isolation;
- visualization job + NDJSON stream.

### Backend Regression Suite

```powershell
dotnet test .\Backend\BDFleVi\Tests\BDFleVi.Tests\BDFleVi.Tests.csproj
```

Результат:

```text
130 passed
```

### k6 Load Test

Файл:

```text
Tests/Load/k6-visualization-load.js
```

Запуск:

```powershell
cd "C:\Users\denys\OneDrive\Документи\Thesis"
k6 run .\Tests\Load\k6-visualization-load.js
```

Результат для dataset на `100 000` записів:

```text
12/12 checks passed
http_req_failed = 0.00%
dataset_upload_duration = 6.17s
visualization_job_create_duration = 466ms
visualization_stream_duration = 10.91s
visualization_point_events = 200
visualization_progress_events = 102
visualization_stream_events = 304
```

Висновок: MVP-межа у `100 000` records підтверджена функціональним, інтеграційним і навантажувальним тестуванням.
