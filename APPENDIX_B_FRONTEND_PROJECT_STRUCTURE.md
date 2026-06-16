# Додаток Б. Структура frontend-частини BDFleVi

У цьому додатку наведено стислий опис основних файлів frontend-частини застосунку. Повний код не дублюється, оскільки головний файл інтерфейсу є достатньо великим. Натомість подано карту структури React SPA, що пояснює призначення кожного важливого файлу.

## Загальний Огляд

Frontend реалізовано як React Single Page Application, зібраний через Vite. Для стилізації використано Bootstrap і власний CSS, а для побудови графіків — Apache ECharts. Автоматизовані browser tests реалізовано через Playwright, а component tests — через Vitest.

```text
Frontend/
  src/                 основний React-код
  src/charts/          lazy-loaded ECharts runtime
  src/test/            test setup
  e2e/                 Playwright e2e tests
  package.json         scripts і залежності
  vite.config.js       Vite configuration
  playwright.config.js Playwright configuration
```

## Кореневі Файли Frontend

`Frontend/package.json`  
Опис frontend-проєкту. Містить scripts для development server, production build, Vitest і Playwright, а також залежності React, Bootstrap, ECharts і test libraries.

`Frontend/package-lock.json`  
Фіксує точні версії npm-залежностей. Потрібний для відтворюваного встановлення frontend-середовища.

`Frontend/index.html`  
HTML entry point для Vite-застосунку. Містить root DOM element, у який монтується React.

`Frontend/vite.config.js`  
Конфігурація Vite development/build pipeline. Визначає React plugin, development port і build-параметри.

`Frontend/vitest.config.js`  
Конфігурація Vitest для component/unit tests frontend-частини.

`Frontend/playwright.config.js`  
Конфігурація Playwright e2e tests. Визначає base URL, browser profile, test directory і автоматичний запуск Vite server.

`Frontend/.env.example`  
Приклад environment configuration для frontend API base URL.

`Frontend/TESTING.md`  
Документ із командами запуску frontend tests і коротким manual smoke checklist.

`Frontend/frontend.out.log`, `Frontend/frontend.err.log`  
Локальні runtime logs Vite/frontend server. Не є частиною архітектури, але можуть бути корисні для debugging.

## Source Files

### `Frontend/src/main.jsx`

Entry point React-застосунку. Підключає Bootstrap, Bootstrap Icons, глобальні стилі та монтує компонент `App` у DOM.

### `Frontend/src/App.jsx`

Головний файл frontend-логіки. Містить структуру React SPA, сторінки Datasets, Analytics і Settings, auth-flow, API calls, upload/delete dataset, запуск visualization job, обробку NDJSON stream, cancel job, побудову ECharts options і UI state management.

Оскільки поточний MVP є компактним застосунком, значна частина UI-логіки зосереджена саме в `App.jsx`. Для майбутнього масштабування цей файл можна розділити на окремі feature modules: `auth`, `datasets`, `analytics`, `settings`, `charts` і `api`.

### `Frontend/src/styles.css`

Глобальні стилі застосунку. Описує layout, sidebar, сторінки Datasets/Analytics/Settings, sticky analytics controls, chart cards, progress area, range slider, таблиці, кнопки та responsive behavior.

### `Frontend/src/charts/echartsRuntime.js`

Lazy-loaded wrapper для Apache ECharts. Дає змогу винести важку chart-бібліотеку в окремий chunk і завантажувати її лише тоді, коли користувач переходить до visualization flow.

### `Frontend/src/test/setup.jsx`

Test setup для Vitest і React Testing Library. Підключає додаткові matchers і налаштовує тестове середовище.

### `Frontend/src/App.test.jsx`

Component/regression tests для React-застосунку. Перевіряє основні UI-сценарії з mocked API та stream responses.

## Playwright E2E Tests

### `Frontend/e2e/app.spec.js`

Smoke e2e test, який перевіряє базовий flow: upload dataset і споживання visualization stream.

### `Frontend/e2e/functional.spec.js`

Основний набір functional e2e tests для розділу 5. Перевіряє реєстрацію, login/logout, upload/delete dataset, grouped visualization, Settings → Analytics flow і readable error state.

## Основні Frontend Сценарії

### Datasets Page

Відповідає за завантаження dataset, перегляд списку доступних dataset, оновлення таблиці та видалення dataset. Працює з backend endpoint-ами `/api/v1/datasets`.

### Analytics Page

Дає змогу обрати dataset, X-axis column, Y-axis metrics, category grouping, chart type, missing values mode, normalization, aggregation method, bin size, streaming strategy і chart redraw interval. Після натискання `Run Visualization` створює visualization job і читає NDJSON stream.

### Settings Page

Дозволяє задати default visualization options, які потім застосовуються в Analytics. Це зменшує кількість повторюваних дій для користувача.

### Chart Rendering

Графіки будуються через Apache ECharts. Frontend отримує stream events, накопичує точки, контролює частоту redraw і формує chart options для line, bar і scatter visualizations.

### Stream Handling

Frontend читає NDJSON stream від backend. Події `progress` оновлюють progress bar, `point` додають дані до chart state, `completed` завершує job, `error` показує user-facing error, а `canceled` переводить інтерфейс у canceled state.

## Файли, Які Не Доцільно Виносити В Додаток

`Frontend/node_modules/`  
Встановлені npm-залежності. Не є частиною власного коду застосунку.

`Frontend/dist/`  
Production build output, якщо він створений. Генерується автоматично.

`Frontend/test-results/`  
Тимчасові результати Playwright. Корисні для debugging, але не для архітектурного опису.

`Frontend/frontend.out.log`, `Frontend/frontend.err.log`  
Локальні logs development server. Не варто включати в друкований додаток.

## Висновок

Frontend-частина BDFleVi є компактною React SPA, у якій основна бізнес-логіка інтерфейсу зосереджена в `App.jsx`, а важка chart-бібліотека винесена в lazy-loaded runtime. Така структура є достатньою для MVP і водночас залишає можливість подальшої декомпозиції на окремі feature modules.
