# Додаток А. Структура backend-частини BDFleVi

У цьому додатку наведено стислий опис основних файлів і тек backend-частини застосунку. Код не дублюється повністю, оскільки повний лістинг проєкту є надто великим для друкованого додатку. Натомість подано карту структури, яка пояснює призначення основних модулів.

## Загальний Огляд

Backend реалізовано як ASP.NET Core Web API з MongoDB як основним сховищем даних. Архітектура поділена на контролери, application services, domain models, contracts, infrastructure adapters, validation, preprocessing та automated tests.

```text
Backend/
  BDFleVi/
    BDFleVi/                 основний ASP.NET Core API проєкт
    Tests/BDFleVi.Tests/     backend tests
    API_CONTRACT.md          HTTP API contract
    PROCESSING_RULES.md      формальні правила preprocessing
    TESTING.md               команди запуску backend tests
```

## Кореневі Файли Backend

`Backend/BDFleVi/BDFleVi.slnx`  
Solution-файл backend-частини. Об’єднує основний API-проєкт і тестовий проєкт.

`Backend/BDFleVi/API_CONTRACT.md`  
Документує основні HTTP endpoint-и, request/response models, auth-flow, dataset API та NDJSON stream events.

`Backend/BDFleVi/PROCESSING_RULES.md`  
Містить формалізовані правила filtering, null handling, normalization і binned aggregation.

`Backend/BDFleVi/TESTING.md`  
Описує запуск backend integration tests і повного regression suite.

`Backend/BDFleVi/backend.out.log`, `Backend/BDFleVi/backend.err.log`  
Локальні runtime logs backend-сервера. Для архітектури не є ключовими, але корисні під час debugging.

## Основний API Проєкт

### Конфігурація Та Composition Root

`Backend/BDFleVi/BDFleVi/BDFleVi.csproj`  
Файл проєкту ASP.NET Core API. Містить залежності backend-частини.

`Backend/BDFleVi/BDFleVi/Program.cs`  
Composition root застосунку. Реєструє controllers, services, repositories, authentication, authorization, CORS, rate limiting, MongoDB initialization, middleware та OpenAPI.

`Backend/BDFleVi/BDFleVi/appsettings.json`  
Базова конфігурація backend: MongoDB, JWT, CORS, job lifecycle та інші параметри.

`Backend/BDFleVi/BDFleVi/appsettings.Development.json`  
Development-конфігурація для локального запуску.

`Backend/BDFleVi/BDFleVi/BDFleVi.http`  
Допоміжний файл для ручного запуску HTTP-запитів із IDE.

`Backend/BDFleVi/BDFleVi/Properties/launchSettings.json`  
Локальні профілі запуску ASP.NET Core застосунку.

## Options

`Options/MongoDbOptions.cs`  
Typed configuration для MongoDB connection string і database name.

`Options/JwtOptions.cs`  
Typed configuration для JWT issuer, audience, signing key і часу життя token.

`Options/CorsPolicyOptions.cs`  
Typed configuration для allowed origins frontend-частини.

`Options/VisualizationJobOptions.cs`  
Параметри lifecycle visualization jobs: active job limits, retention policy, cleanup interval і batch size.

## Controllers

`Controllers/ApiRoutes.cs`  
Централізовані route constants для versioned API.

`Controllers/AuthController.cs`  
HTTP API для register, login і refresh token.

`Controllers/DatasetsController.cs`  
HTTP API для upload, list, get, delete dataset і synchronous visualization debug-flow.

`Controllers/VisualizationsController.cs`  
HTTP API для створення visualization job, читання NDJSON stream, отримання job snapshot і cancel operation.

`Controllers/HealthController.cs`  
Endpoint `/health`, який перевіряє стан API та MongoDB.

`Controllers/DevelopmentMaintenanceController.cs`  
Development-only endpoint-и для очищення тестових smoke-users.

## Application Services

`Application/Services/AuthService.cs`  
Координує register, login і refresh-flow. Працює з user repository, password hasher і JWT token service.

`Application/Services/JwtTokenService.cs`  
Створює JWT access tokens для authenticated users.

`Application/Services/DatasetUploadService.cs`  
Обробляє upload dataset: валідація, parsing, raw file storage, metadata persistence і запис parsed records у MongoDB.

`Application/Services/DatasetQueryService.cs`  
Повертає dataset metadata для поточного користувача.

`Application/Services/DatasetDeletionService.cs`  
Видаляє dataset metadata, records і raw file з урахуванням ownership checks.

`Application/Services/VisualizationService.cs`  
Синхронний visualization flow для малих dataset або debug-сценаріїв.

`Application/Services/PersistentVisualizationJobService.cs`  
Основний сервіс visualization job lifecycle. Створює jobs, запускає background processing, зберігає stream events, підтримує replay і cancel.

`Application/Services/VisualizationJobCleanupService.cs`  
Background service для очищення старих terminal jobs і persisted stream events.

## Validation

`Application/Validation/DatasetValidator.cs`  
Центральна валідація dataset upload, preprocessing options, column mapping, filters, chart type і streaming strategy.

`Application/Abstractions/Validation/IDatasetValidator.cs`  
Інтерфейс validator service, який використовується application layer.

## Parsing

`Application/Parsing/CsvDatasetParser.cs`  
Парсер CSV-файлів. Перетворює табличні дані на internal parsed dataset model.

`Application/Parsing/JsonDatasetParser.cs`  
Парсер JSON dataset.

`Application/Parsing/DatasetParserFactory.cs`  
Обирає відповідний parser залежно від формату файлу.

`Application/Abstractions/Parsing/IDatasetParser.cs`  
Контракт parser-а dataset.

`Application/Abstractions/Parsing/IDatasetParserFactory.cs`  
Контракт фабрики parser-ів.

## Preprocessing

`Application/Preprocessing/PreprocessingPipeline.cs`  
Координує послідовне застосування filtering, null handling, normalization і aggregation.

`Application/Preprocessing/FilteringService.cs`  
Застосовує filter rules до records.

`Application/Preprocessing/DropNullHandlingStrategy.cs`  
Видаляє records із null-значеннями.

`Application/Preprocessing/FillWithMeanNullHandlingStrategy.cs`  
Заповнює missing numeric values середнім значенням колонки.

`Application/Preprocessing/InterpolateNullHandlingStrategy.cs`  
Виконує лінійну інтерполяцію missing numeric values між сусідніми відомими значеннями.

`Application/Preprocessing/NoNormalizationStrategy.cs`  
Повертає дані без нормалізації.

`Application/Preprocessing/MinMaxNormalizationStrategy.cs`  
Масштабує numeric values у діапазон `[0, 1]`.

`Application/Preprocessing/ZScoreNormalizationStrategy.cs`  
Виконує Z-Score normalization.

`Application/Preprocessing/BinnedAggregationStrategy.cs`  
Зменшує кількість точок через aggregation у fixed-size bins.

`Application/Preprocessing/DatasetValue.cs`  
Допоміжний клас для визначення та перетворення numeric values.

`Application/Abstractions/Preprocessing/*`  
Інтерфейси preprocessing-компонентів. Вони дозволяють ізолювати реалізації стратегій від application layer.

## Visualization

`Application/Visualization/VisualizationStreamProcessor.cs`  
Головний streaming processor. Виконує preprocessing passes, формує binned points, підтримує category series, progress events і NDJSON stream events.

`Application/Visualization/EChartsPayloadMapper.cs`  
Перетворює backend visualization payload у формат, придатний для Apache ECharts.

`Application/Abstractions/Visualization/IVisualizationStreamProcessor.cs`  
Контракт streaming processor.

`Application/Abstractions/Visualization/IEChartsPayloadMapper.cs`  
Контракт mapper-а для ECharts payload.

## Contracts

`Application/Contracts/Auth/*`  
DTO для register, login, auth response і authenticated user data.

`Application/Contracts/Datasets/*`  
DTO для upload request/result, dataset summary, columns і parsed dataset models.

`Application/Contracts/Preprocessing/*`  
DTO для preprocessing options, filters і streaming strategy constants.

`Application/Contracts/Visualization/*`  
DTO для create job request, job snapshot, stream events, points, metadata, stored events і chart series.

Ці файли не містять складної логіки, але визначають стабільний контракт між контролерами, сервісами та frontend.

## Domain Models

`Domain/Users/ApplicationUser.cs`  
Domain model користувача.

`Domain/Datasets/DatasetMetadata.cs`  
Метадані dataset: owner, file name, format, status, columns, record count і timestamps.

`Domain/Datasets/DatasetRecord.cs`  
Один parsed record dataset, що зберігається у MongoDB.

`Domain/Datasets/DatasetColumn.cs`  
Опис колонки dataset.

`Domain/Datasets/DatasetColumnType.cs`  
Enum типів колонок.

`Domain/Datasets/DatasetFileFormat.cs`  
Enum підтриманих форматів файлів.

`Domain/Datasets/DatasetProcessingStatus.cs`  
Enum статусів обробки dataset.

`Domain/Preprocessing/NullHandlingMode.cs`  
Enum режимів обробки missing values.

`Domain/Preprocessing/NormalizationMode.cs`  
Enum режимів normalization.

`Domain/Preprocessing/AggregationMethod.cs`  
Enum aggregation methods.

## Infrastructure

### Persistence

`Infrastructure/Persistence/MongoDatasetRepository.cs`  
MongoDB repository для dataset metadata і dataset records.

`Infrastructure/Persistence/MongoUserRepository.cs`  
MongoDB repository для users.

`Infrastructure/Persistence/MongoVisualizationJobRepository.cs`  
MongoDB repository для visualization jobs і persisted stream events.

`Infrastructure/Persistence/MongoDbInitializer.cs`  
Створює collections та indexes, потрібні для стабільної роботи MongoDB layer.

`Infrastructure/Persistence/IMongoDbInitializer.cs`  
Контракт MongoDB initialization service.

### Storage

`Infrastructure/Storage/FileSystemDatasetStorage.cs`  
Зберігає raw uploaded files у file system.

### Errors

`Infrastructure/Errors/ApiExceptionHandlingMiddleware.cs`  
Глобальний middleware для typed API errors.

`Application/Errors/ApiException.cs`  
Application exception для контрольованих API-помилок.

`Application/Errors/ApiErrorResponse.cs`  
Стандартна response envelope для API errors.

`Application/Errors/ApiErrorCode.cs`  
Набір error codes.

### Security

`Infrastructure/Security/SecurityHeadersMiddleware.cs`  
Додає security headers до HTTP responses.

`Application/Security/RateLimitPolicyNames.cs`  
Містить імена rate limit policies.

## Tests

`Tests/BDFleVi.Tests/BDFleVi.Tests.csproj`  
Тестовий проєкт backend-частини.

`Tests/BDFleVi.Tests/Auth/*`  
Тести auth service і JWT token generation.

`Tests/BDFleVi.Tests/Controllers/*`  
Тести контролерів і API versioning.

`Tests/BDFleVi.Tests/Errors/*`  
Тести global error middleware.

`Tests/BDFleVi.Tests/Integration/*`  
Інтеграційні тести API з real MongoDB через `WebApplicationFactory`.

`Tests/BDFleVi.Tests/Parsing/*`  
Тести CSV/JSON parser-ів.

`Tests/BDFleVi.Tests/Persistence/*`  
Тести MongoDB initialization.

`Tests/BDFleVi.Tests/Preprocessing/*`  
Тести preprocessing rules: null handling, normalization, aggregation і pipeline.

`Tests/BDFleVi.Tests/Security/*`  
Тести security headers і rate limit attributes.

`Tests/BDFleVi.Tests/Services/*`  
Тести application services: dataset upload/delete, visualization service, job lifecycle і cleanup.

`Tests/BDFleVi.Tests/Validation/*`  
Тести validation rules.

`Tests/BDFleVi.Tests/Visualization/*`  
Тести visualization stream processor і ECharts payload mapper.

## Файли, Які Не Доцільно Виносити В Додаток

`bin/`, `obj/`  
Generated build artifacts. Не мають змістовної цінності для опису архітектури.

`*.out.log`, `*.err.log`  
Локальні runtime logs. Їх можна використовувати для debugging, але вони не є частиною архітектурної документації.
