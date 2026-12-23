# TechSupport — контейнерная версия

Учебный проект: C# / ASP.NET Core (.NET 8), SQL Server 2022, Docker Compose, GitHub Actions. Основан на исходном WinForms-проекте «Служба технической поддержки» и его DataSet.

## Запуск
1. Запустить Docker Desktop (Linux containers).
2. Создать файл `.env` на основе `.env.example`, указать сложный пароль. Не публиковать `.env`.
3. Выполнить `docker compose up -d --build`.
4. Проверить `docker compose ps` и открыть http://localhost:5088.
5. Зарегистрировать заявку, назначить специалиста, изменить статус и сохранить.

База TechSupport создается при первом запуске; данные хранятся в именованном томе. Справочники демонстрационные. Веб-демо доступно локально и не предназначено для публичного размещения без авторизации.

Проверка API: `GET /health`, `GET /api/lookups`, `GET /api/tickets`, `POST /api/tickets`, `PUT /api/tickets/{id}`. Интеграционный тест: `bash smoke-test.sh`.

Остановка: `docker compose down` (том сохраняется).
