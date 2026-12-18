# Личный бюджет • ПМ.03
Откройте Budget.sln в Visual Studio 2022 (17.8 или новее с SDK .NET 8 и компонентами ASP.NET Core). Дождитесь восстановления NuGet и нажмите F5. Альтернатива в терминале из каталога решения — dotnet run --project Budget.csproj. После запуска откройте http://127.0.0.1:5187/swagger для просмотра API.
В консоли выберите 1, задайте логин и пароль от 8 символов. Затем 2 — счёт, 4 — категория, 6 — операция, 9 — сводка. В меню суммы вводятся в рублях, в API — в целых копейках. Даты в формате ГГГГ-ММ-ДД.

## Запуск и проверка

1. Полностью распакуйте архив. Установите SDK .NET 8 и среду ASP.NET Core 8, если они отсутствуют. Для первого восстановления пакетов нужен доступ к NuGet. В Visual Studio выберите проект Budget и F5 без аргументов.
2. Для запуска через терминал выполните из папки с Budget.sln
   ~~~powershell
   dotnet restore Budget.sln
   dotnet build Budget.sln
   dotnet run --project Budget.csproj
   ~~~
3. Для работы без меню добавьте после команды запуска `-- --api`. Сервер доступен только на 127.0.0.1. Чтобы завершить работу, выберите 0 или нажмите Ctrl+C в режиме API.
4. Для проверки остановите приложение и выполните `dotnet run --project Budget.csproj -- --test`. Используется отдельная временная БД. Ожидается 38 успешных проверок. В готовой сборке используйте `.\Budget.exe --test`. Тесты останавливаются на первом несовпадении.
5. Переменные окружения необязательны. В PowerShell задайте, например, `$env:BUDGET_PORT="5190"` и `$env:BUDGET_DB="demo.db"` до запуска. По умолчанию используются порт 5187 и budget.db в рабочем каталоге. При смене каталога укажите абсолютный путь к той же БД.

## API

Swagger UI доступен по /swagger, OpenAPI JSON по /swagger/v1/swagger.json. Пример для новой БД

- POST /register и POST /login с телом `{"login":"student","password":"demo-pass-123"}`. В Swagger нажмите Authorize и вставьте значение token. В HTTP передавайте Authorization: Bearer <token>. GET /me возвращает профиль, POST /logout завершает сеанс.
- POST /accounts с `{"name":"Карта","opening":100000}`, POST /categories с `{"name":"Еда","kind":"expense"}`. GET по этим путям возвращает списки. Для дохода используйте income.
- POST /transactions с `{"accountId":1,"categoryId":1,"amount":62000,"day":"2026-02-28","note":"Покупки"}`. Подставляйте выданные ID. GET, PUT с полным телом и DELETE доступны по /transactions/{id}.
- GET /transactions?from=2026-02-01&to=2026-02-28&kind=expense&categoryId=1. Фильтры необязательны, границы включены. GET /summary принимает from и to и возвращает доходы, расходы, разность и группы.
- PUT /budgets с `{"categoryId":1,"month":"2026-02","cap":50000}` создаёт или заменяет лимит. GET /budgets?month=2026-02 возвращает spent, remaining, overrun и status (within, reached, exceeded). DELETE /budgets/{id} снимает лимит.
- Обычный ответ 200, создание через POST возвращает 201. Ошибки 400 (формат), 401 (вход), 404 (нет записи), 409 (конфликт), 422 (значение). Пример `{"status":409,"error":"Недостаточно средств"}`.

## Схема данных

~~~mermaid
erDiagram
    users ||--o{ accounts : owns
    users ||--o{ categories : owns
    users ||--o{ transactions : records
    users ||--o{ budgets : plans
    accounts ||--o{ transactions : contains
    categories ||--o{ transactions : classifies
    categories ||--o{ budgets : limits
~~~

Первичный ключ каждой таблицы — id. owner ссылается на users.id. Подробные поля и ограничения приведены в schema.sql. Итоговый баланс учитывает все даты, в том числе будущие. Лимит одной расходной категории суммирует операции всех счетов за календарный месяц. Валюта — рубль. Сессии хранятся в памяти до выхода или перезапуска. Для демонстрации используйте учебные данные.

## Версии

Метка day5 соответствует первой неделе, day10 — итоговой версии. История локальная. Если получен файл Budget.bundle, выполните `git clone Budget.bundle Budget` в пустом каталоге рядом с файлом. Для просмотра этапов используйте `git log --oneline --decorate`. 
