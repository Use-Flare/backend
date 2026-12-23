# Pulse · Backend · Спринт 1

Четыре процесса на C# и .NET 10. В Auth находятся аккаунты и сессии, в Media — файлы и FFmpeg, в Payments — эксперимент с callback LiqPay. Mailer читает очередь RabbitMQ. Общей базы у сервисов нет. Только Auth работает с PostgreSQL. Web и Mobile могут использовать три отдельных адреса API.

## Быстрый запуск на Windows

1. Распакуй ZIP целиком в обычную папку, например C:\Projects\Pulse. Запусти Docker Desktop в режиме Linux containers.
2. Запусти **start.bat**. При первом запуске он создаст .env с локальными ключами, папку inbox и соберёт контейнеры. Интернет нужен для скачивания образов и пакетов. Отдельно ставить .NET, FFmpeg и PostgreSQL не требуется.
3. Проверь [Auth](http://localhost:5101/health), [Media](http://localhost:5102/health) и [Payments](http://localhost:5103/health). Дождись ответа {"status":"ok"}. Это проверка процесса. Зависимости и обработку запросов проверяют тесты.
4. Запусти **tests.bat**. Ожидается строка **All 41 checks passed**. Тесты создают двух пользователей, письма и аудиозапись. Запускай на локальной базе в режиме local. Если видишь 429, подожди минуту перед повтором.
5. Для чтения кода открой Pulse.slnx в IDE с поддержкой .NET 10. Начни с Auth/Program.cs и Auth/AuthController.cs.

Команды PowerShell из папки проекта

```powershell
.\start.bat
docker compose ps
docker compose logs --tail 50 auth mailer
docker compose --profile test run --rm tests
docker compose down
```

Команда down сохраняет данные. Не удаляй .env после создания томов, иначе пароли PostgreSQL и RabbitMQ перестанут совпадать. После правок исходников повторно запусти start.bat. Для ручного запуска скопируй .env.example в .env, замени демонстрационные значения и выполни docker compose up -d --build. Используй длинные случайные буквенно-цифровые значения. На Linux предоставь пользователю app контейнера Mailer право записи в каталог inbox.

## Проверка руками

- [Auth Swagger](http://localhost:5101/swagger) → POST /auth/register → Try it out. Введи `{"email":"gleb@example.org","password":"Music_12345"}`. Нажми Execute. Результат 202.
- Подожди пару секунд. Открой свежий файл .txt в папке inbox рядом с start.bat. Скопируй последнюю строку целиком в браузер и нажми «Подтвердить». Если потерял письмо, вызови /auth/resend с одним полем email.
- POST /auth/login с теми же данными вернёт accessToken и refreshToken. В Authorize вставь только значение accessToken без кавычек. Проверь GET /auth/me.
- [Media Swagger](http://localhost:5102/swagger) → Authorize с тем же JWT → POST /audio. Выбери MP3 или WAV длительностью от 15 секунд. В GET /audio/{id} вставь полученный id, установи preview=true. Чужой id даст 404.
- Для сброса пароля вызови /auth/forgot с email, открой новую ссылку и введи новый пароль. Все старые сессии перестанут работать.
- [Payments Swagger](http://localhost:5103/swagger) показывает форму callback. В tests/Program.cs есть пример генерации корректной и неверной подписи с локальным ключом. Реальных списаний нет.

## Почта

По умолчанию MAIL_MODE=local. Письма в inbox содержат одноразовые ссылки. Не публикуй папку и .env. Для Resend задай MAIL_MODE=resend, RESEND_KEY и MAIL_FROM с разрешённым отправителем. Укажи в PUBLIC_URL доступный получателю адрес Auth без пути, на внешнем стенде используй HTTPS. Затем выполни docker compose up -d --force-recreate auth mailer. Для возврата к тестам восстанови local и пересоздай эти сервисы.

Mailer передаёт Idempotency-Key и повторяет запрос до трёх раз. После трёх ошибок сообщение попадает в mail.failed. Если Auth сохранил аккаунт, но RabbitMQ был недоступен, после восстановления используй resend или forgot. Полного transactional outbox нет. Письма и очередь содержат чувствительные данные, логи не должны содержать тело запросов или ключи.

## Роли и БД

Миграция Auth/Migrations/Initial.cs применяется автоматически через EF Core. Внутри обычный SQL для PostgreSQL. Users, Roles и RefreshTokens создаются при первом запуске. Для паролей используется PasswordHasher из ASP.NET Core Identity. Сессии и одноразовые ссылки реализованы отдельно. В БД хранятся хеши случайных токенов. Guest означает запрос без входа. Listener и Artist имеют доступ к своему аудио. Moderator и Admin дополнительно видят список пользователей. Только Admin блокирует и разблокирует обычные аккаунты. На время спринта назначение ролей доступно через БД.

Чтобы проверить Admin, сначала зарегистрируй и подтверди локальный тестовый аккаунт. В PowerShell открой psql командой `docker compose exec db psql -U pulse -d pulse`. Внутри выполни

```sql
UPDATE "Users" SET "Role"='Admin' WHERE "Email"='gleb@example.org';
\q
```

Войди повторно. Для блокировки используй другой тестовый аккаунт и PUT /auth/users/{id}/block?blocked=true. Чтобы разблокировать, передай false.

## Что согласовать с командой

В docs лежат снимки OpenAPI 3 и описание контракта. Форматы, лимиты, правила доступа и адреса — предложения для Web/Mobile. Потребуются согласование, ревью, интеграция с основным репозиторием и параметры стенда от OPS. Этот репозиторий рассчитан на локальную разработку. Для браузерного фронтенда с другого origin понадобятся разрешённые CORS-адреса или прокси. Для телефона localhost указывает на сам телефон.
