# Class Model Alignment Notes

Цей документ фіксує, які частини розділу про статичну структуру системи потрібно підкоригувати відповідно до фактичної реалізації BDFleVi.

## Примітки До Тексту

1. **Архітектура backend має більше шарів, ніж лише API Layer та Application Layer.**  
   У тексті варто згадати щонайменше чотири логічні рівні: `Controllers` (HTTP API), `Application` (сервіси, валідація, preprocessing, visualization), `Infrastructure` (MongoDB, file storage, middleware), `Domain` (внутрішні доменні моделі dataset/user). Окремо існують `Application.Contracts`, які виконують роль DTO/API-контрактів.

2. **Назва контролера DatasetController не відповідає коду.**  
   У реалізації використовується `DatasetsController`, а не `DatasetController`. Крім нього є `AuthController` для автентифікації та `VisualizationsController` для asynchronous visualization jobs і NDJSON streaming.

3. **Метод `visualize` у `DatasetsController` не є головним шляхом MVP-візуалізації.**  
   У `DatasetsController` справді є endpoint `POST /datasets/{datasetId}/visualize`, який повертає готовий payload. Але актуальний інтерактивний flow MVP використовує `VisualizationsController`: `POST /visualizations` створює job, а `GET /visualizations/{jobId}/stream` віддає stream events.

4. **UploadService у тексті варто перейменувати на `DatasetUploadService`.**  
   Реальний сервіс називається `DatasetUploadService` і реалізує `IDatasetUploadService` та `IUploadStrategy`. Він відповідає за validation, parser selection, raw file storage, metadata persistence і batch insert records у MongoDB.

5. **`IUploadStrategy` існує, але не є повноцінним набором взаємозамінних стратегій у поточному MVP.**  
   У коді `DatasetUploadService` зареєстрований і як `IDatasetUploadService`, і як `IUploadStrategy`. Це залишає місце для майбутнього розширення, але зараз немає кількох окремих upload strategy implementations на кшталт S3/Azure/local.

6. **Repository pattern реалізовано трьома основними репозиторіями.**  
   Варто згадати `IDatasetRepository -> MongoDatasetRepository`, `IVisualizationJobRepository -> MongoVisualizationJobRepository`, `IUserRepository -> MongoUserRepository`. Саме вони ізолюють Application Layer від MongoDB driver.

7. **Strategy pattern реально застосований до preprocessing, але не всюди однаково.**  
   `INullHandlingStrategy` має реалізації `DropNullHandlingStrategy`, `FillWithMeanNullHandlingStrategy`, `InterpolateNullHandlingStrategy`. `INormalizationStrategy` має `NoNormalizationStrategy`, `MinMaxNormalizationStrategy`, `ZScoreNormalizationStrategy`. `IBinnedAggregationStrategy` наразі має одну основну реалізацію `BinnedAggregationStrategy`.

8. **`PreprocessingPipeline` існує, але streaming job використовує окремий processor.**  
   Текст може описувати `PreprocessingPipeline` як синхронний application pipeline для побудови payload. Проте головна MVP-візуалізація з progressive streaming реалізована через `PersistentVisualizationJobService` і `VisualizationStreamProcessor`, який генерує stream events (`created`, `progress`, `point`, `completed`, `error`, `canceled`).

9. **DTO pattern реалізовано через `Application.Contracts`, але дані не передаються одним великим масивом у головному flow.**  
   Для synchronous endpoint існує `VisualizationPayloadDto`. Для stream flow використовуються `VisualizationJobCreatedDto`, `VisualizationJobSnapshot`, `VisualizationStreamEventDto`, `VisualizationPointDto`, `VisualizationMetadataDto`. Основний MVP flow передає дані поступово у форматі NDJSON.

10. **Потрібно згадати валідацію як окремий компонент.**  
    `DatasetValidator` реалізує `IDatasetValidator` і перевіряє upload constraints, preprocessing options, supported modes, selected columns, filters та streaming strategy.

11. **Парсинг CSV/JSON винесений в окремий factory + parser abstraction.**  
    `DatasetParserFactory` вибирає конкретний parser (`CsvDatasetParser` або `JsonDatasetParser`) за форматом файлу. Це важливе місце для опису extensibility: додавання нового формату не повинно змінювати controllers.

12. **Збереження dataset складається з двох частин.**  
    `IDatasetStorage -> FileSystemDatasetStorage` відповідає за raw file storage, а `IDatasetRepository -> MongoDatasetRepository` відповідає за metadata і parsed records. Текст не повинен зводити persistence лише до файлової системи або лише до MongoDB.

13. **Authentication є частиною класової моделі.**  
    Реальна система має `AuthController`, `AuthService`, `JwtTokenService`, `IUserRepository`, `MongoUserRepository`, а також `ApplicationUser`. Це варто додати до діаграми, якщо вона описує весь backend, а не тільки dataset/visualization модуль.

14. **Background cleanup є частиною job lifecycle.**  
    `VisualizationJobCleanupService` видаляє старі terminal jobs/events за retention policy. Це не центральний клас для діаграми, але його варто згадати як підтримувальний lifecycle компонент.

15. **Open/Closed Principle варто сформулювати обережніше.**  
    Система справді добре розширюється через DI, parsers, repositories і preprocessing strategies. Але додавання нового режиму preprocessing може потребувати не лише нового класу, а й оновлення enum/contract values, validation rules і frontend options. Тобто архітектура зменшує обсяг змін, але не робить extension повністю безконтактним.

## Recommended Class Diagram Scope

Для розділу про класову модель найкраще показати backend як набір взаємодіючих шарів:

- API controllers: `AuthController`, `DatasetsController`, `VisualizationsController`
- Application services: `AuthService`, `DatasetUploadService`, `DatasetQueryService`, `DatasetDeletionService`, `VisualizationService`, `PersistentVisualizationJobService`
- Processing components: `VisualizationStreamProcessor`, `PreprocessingPipeline`, preprocessing strategies, parsers, validator
- Repositories/storage: Mongo repositories, file storage
- Domain/contracts: dataset records/metadata, user, visualization DTOs

## PlantUML Class Diagram

```plantuml
@startuml
skinparam packageStyle rectangle
skinparam classAttributeIconSize 0

package "API Controllers" {
  class AuthController
  class DatasetsController
  class VisualizationsController
}

package "Application Services" {
  interface IAuthService
  class AuthService
  interface IJwtTokenService
  class JwtTokenService

  interface IDatasetUploadService
  class DatasetUploadService
  interface IDatasetQueryService
  class DatasetQueryService
  interface IDatasetDeletionService
  class DatasetDeletionService

  interface IVisualizationService
  class VisualizationService
  interface IVisualizationJobService
  class PersistentVisualizationJobService
}

package "Validation And Parsing" {
  interface IDatasetValidator
  class DatasetValidator
  interface IDatasetParserFactory
  class DatasetParserFactory
  interface IDatasetParser
  class CsvDatasetParser
  class JsonDatasetParser
}

package "Visualization And Preprocessing" {
  interface IVisualizationStreamProcessor
  class VisualizationStreamProcessor
  interface IEChartsPayloadMapper
  class EChartsPayloadMapper

  interface IPreprocessingPipeline
  class PreprocessingPipeline
  interface IFilteringService
  class FilteringService
  interface INullHandlingStrategy
  class DropNullHandlingStrategy
  class FillWithMeanNullHandlingStrategy
  class InterpolateNullHandlingStrategy
  interface INormalizationStrategy
  class NoNormalizationStrategy
  class MinMaxNormalizationStrategy
  class ZScoreNormalizationStrategy
  interface IBinnedAggregationStrategy
  class BinnedAggregationStrategy
}

package "Persistence And Storage" {
  interface IUserRepository
  class MongoUserRepository
  interface IDatasetRepository
  class MongoDatasetRepository
  interface IVisualizationJobRepository
  class MongoVisualizationJobRepository
  interface IDatasetStorage
  class FileSystemDatasetStorage
  interface IUploadStrategy
}

package "Domain Models" {
  class ApplicationUser
  class DatasetMetadata
  class DatasetRecord
  class DatasetColumn
}

package "DTO Contracts" {
  class AuthResponse
  class DatasetUploadRequest
  class DatasetUploadResult
  class DatasetSummaryDto
  class PreprocessingOptionsDto
  class VisualizationJobCreatedDto
  class VisualizationJobSnapshot
  class VisualizationStreamEventDto
  class VisualizationPointDto
  class VisualizationPayloadDto
}

AuthController --> IAuthService
IAuthService <|.. AuthService
AuthService --> IUserRepository
AuthService --> IJwtTokenService
AuthService --> ApplicationUser
IJwtTokenService <|.. JwtTokenService
IUserRepository <|.. MongoUserRepository

DatasetsController --> IDatasetUploadService
DatasetsController --> IDatasetQueryService
DatasetsController --> IDatasetDeletionService
DatasetsController --> IVisualizationService
DatasetsController --> IDatasetRepository

IDatasetUploadService <|.. DatasetUploadService
IUploadStrategy <|.. DatasetUploadService
DatasetUploadService --> IDatasetValidator
DatasetUploadService --> IDatasetParserFactory
DatasetUploadService --> IDatasetRepository
DatasetUploadService --> IDatasetStorage
DatasetUploadService --> DatasetMetadata
DatasetUploadService --> DatasetRecord

IDatasetQueryService <|.. DatasetQueryService
IDatasetDeletionService <|.. DatasetDeletionService
IVisualizationService <|.. VisualizationService
VisualizationService --> IDatasetRepository
VisualizationService --> IDatasetValidator
VisualizationService --> IVisualizationStreamProcessor

IDatasetValidator <|.. DatasetValidator
IDatasetParserFactory <|.. DatasetParserFactory
DatasetParserFactory --> IDatasetParser
IDatasetParser <|.. CsvDatasetParser
IDatasetParser <|.. JsonDatasetParser

VisualizationsController --> IVisualizationJobService
IVisualizationJobService <|.. PersistentVisualizationJobService
PersistentVisualizationJobService --> IVisualizationJobRepository
PersistentVisualizationJobService --> IDatasetRepository
PersistentVisualizationJobService --> IDatasetValidator
PersistentVisualizationJobService --> IVisualizationStreamProcessor
PersistentVisualizationJobService --> VisualizationStreamEventDto

IVisualizationStreamProcessor <|.. VisualizationStreamProcessor
VisualizationStreamProcessor --> DatasetRecord
VisualizationStreamProcessor --> PreprocessingOptionsDto
VisualizationStreamProcessor --> VisualizationStreamEventDto
VisualizationStreamProcessor --> VisualizationPointDto

IEChartsPayloadMapper <|.. EChartsPayloadMapper
IPreprocessingPipeline <|.. PreprocessingPipeline
PreprocessingPipeline --> IFilteringService
PreprocessingPipeline --> INullHandlingStrategy
PreprocessingPipeline --> INormalizationStrategy
PreprocessingPipeline --> IBinnedAggregationStrategy
IFilteringService <|.. FilteringService
INullHandlingStrategy <|.. DropNullHandlingStrategy
INullHandlingStrategy <|.. FillWithMeanNullHandlingStrategy
INullHandlingStrategy <|.. InterpolateNullHandlingStrategy
INormalizationStrategy <|.. NoNormalizationStrategy
INormalizationStrategy <|.. MinMaxNormalizationStrategy
INormalizationStrategy <|.. ZScoreNormalizationStrategy
IBinnedAggregationStrategy <|.. BinnedAggregationStrategy

IDatasetRepository <|.. MongoDatasetRepository
IVisualizationJobRepository <|.. MongoVisualizationJobRepository
IDatasetStorage <|.. FileSystemDatasetStorage

MongoDatasetRepository --> DatasetMetadata
MongoDatasetRepository --> DatasetRecord
DatasetMetadata --> DatasetColumn

AuthController ..> AuthResponse
DatasetsController ..> DatasetUploadRequest
DatasetsController ..> DatasetUploadResult
DatasetsController ..> DatasetSummaryDto
VisualizationsController ..> VisualizationJobCreatedDto
VisualizationsController ..> VisualizationJobSnapshot
VisualizationsController ..> VisualizationStreamEventDto

note right of PersistentVisualizationJobService
  Coordinates asynchronous visualization jobs,
  persists stream events, supports cancelation,
  and exposes replayable job streams.
end note

note right of VisualizationStreamProcessor
  Produces NDJSON stream events:
  created/progress/point/completed/error/canceled.
  Applies filtering, null handling,
  normalization and binned aggregation during streaming.
end note

note bottom of PreprocessingPipeline
  Existing synchronous preprocessing pipeline.
  The main MVP interactive flow uses
  VisualizationStreamProcessor for progressive streaming.
end note

@enduml
```

## Short Text Replacement For The Diagram Description

На діаграмі класів доцільно відобразити не один універсальний `DatasetController`, а три групи HTTP entry points: `AuthController`, `DatasetsController` та `VisualizationsController`. Контролери не містять алгоритмів обробки даних, а делегують роботу application-сервісам через інтерфейси. Такий поділ відображає реальну структуру BDFleVi: автентифікація ізольована в `AuthService`, завантаження та керування датасетами - у dataset services, а інтерактивна візуалізація - у `PersistentVisualizationJobService` та `VisualizationStreamProcessor`.

Окремо варто підкреслити, що preprocessing у фінальній MVP-архітектурі не є одноразовим перетворенням збереженого датасету. Dataset зберігається окремо, а кожна visualization job може запускатися з власними параметрами null handling, normalization, aggregation, chart mapping і streaming strategy.
