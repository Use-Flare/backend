# Контракт первого спринта

Снимки auth.json, media.json и payments.json получены с /swagger/v1/swagger.json каждого сервиса. В Swagger для защищённых методов используй Authorize, в HTTP — Authorization с Bearer и пробелом перед JWT. Имена JSON в camelCase, идентификаторы UUID. Даты на сервере в UTC. Для ошибок ориентируйся на HTTP-код и ProblemDetails (title, status, возможные errors). 204 и 202 без тела. Коды отказов перечислены ниже, Swagger отражает не все варианты.

| Метод Auth · 5101 | Вход | Результат |
|---|---|---|
| POST /auth/register | email, password длиной 8–128 | 202, повтор 409, лишнее поле role 400 |
| POST /auth/resend | email | 202, предыдущая ссылка отменяется |
| POST /auth/confirm | token из письма | 204, повтор или истечение через 60 минут даёт 400 |
| POST /auth/login | email, password | 200 с accessToken, refreshToken, expiresIn в секундах. Ошибка 401, блокировка или неподтверждённая почта 403 |
| POST /auth/refresh | token со значением refreshToken | 200 и новая пара, старая пара сразу недействительна. Повтор 401 |
| POST /auth/logout | Bearer | 204, отзыв текущей пары |
| POST /auth/forgot | email | 202 |
| POST /auth/reset | token, password | 204, истечение через 20 минут или повтор 400 |
| GET /auth/me | Bearer | id, email, role, blocked |
| GET /auth/users | Staff, page от 1, pageSize от 1 до 100 | массив профилей, по умолчанию 20 |
| PUT /auth/users/{id}/block | Admin, query blocked=true или false | 204, 403 или 404 |

JWT действует 15 минут, refresh — 7 дней. Клиенту следует обновлять пару одним запросом и сохранять оба новых значения. Публичные методы Auth делят лимит 30 запросов в минуту на IP. В Media для загрузки и в Payments для callback свои лимиты. При превышении возвращается 429. При недоступности очереди возможен 503. Внутренние ошибки возвращают 500. Ссылки в письмах передают token после #, затем встроенная страница отправляет POST.

## Media · 5102

POST /audio принимает multipart/form-data с полем file. WAV и MP3 до 20 МиБ. Сервер оставляет первые 600 секунд, применяет loudnorm с целью −16 LUFS в один проход и создаёт MP3 128 кбит/с, стерео, 44,1 кГц. Это целевой уровень без гарантии точного результата. Максимум две обработки одновременно и по 90 секунд на проход. Ответ 201 содержит id, stream и preview с относительными путями. Ошибки 400, 401, 413, 422, 429. Полный трек и превью доступны только владельцу. Media проверяет JWT через Auth при каждом запросе. При недоступности Auth воспроизведение недоступно.

Для PowerShell подставь accessToken и id из Swagger

```powershell
$jwt = Read-Host "JWT"
$id = Read-Host "Track ID"
$url = "http://localhost:5102/audio/$id"
curl.exe -i -H "Authorization: Bearer $jwt" -H "Range: bytes=99999999-" $url
curl.exe -D - -H "Authorization: Bearer $jwt" -H "Range: bytes=0-99" $url -o part.bin
curl.exe -H "Authorization: Bearer $jwt" "$url?preview=true" -o preview.mp3
```

Первый запрос даёт 416, второй — 206 и 100 байт, третий — 200. В тесте из 18 секунд получено превью длительностью 15,047 с по ffprobe с учётом кадров MP3. Для короткой записи берётся доступная часть. Поддержан одиночный диапазон. Для Web потребуется клиент, способный передавать Authorization. Обычный тег audio не добавляет этот заголовок сам. Файлы лежат на локальном томе без распределённого хранилища и очистки.

## Payments · 5103

POST /payments/callback принимает application/x-www-form-urlencoded. Поле data — Base64 от UTF-8 JSON с order_id и status. Подпись — Base64 от байтов SHA3-256 для UTF-8 строки privateKey + data + privateKey. Используется исходная строка data. Проверка выполняется только сервером. В Linux-контейнере используется OpenSSL с SHA3. Пример тела до кодирования

```json
{"order_id":"demo","status":"sandbox"}
```

Результат 200 с signatureValid, orderId и status. Неверная подпись даёт 401, некорректный формат — 400. Проверены локально сгенерированные данные. Подпись сама по себе не подтверждает оплату. Нет создания заказов, проверки суммы и валюты, защиты от повторного зачисления или изменения баланса. Для рабочего подключения нужны тестовый магазин, проверка версии подписи и внешний HTTPS-адрес. Описание провайдера — https://www.liqpay.ua/en/doc/api/callback

## Проверки

В tests/Program.cs находятся 41 проверка с настоящими HTTP-запросами, локальной почтой и синтезированным WAV. При подготовке проекта выполнены сборка Release, запуск процессов через .NET с PostgreSQL 16 и RabbitMQ 4, проверка конфигурации Compose через config. Образы Docker и запуск на Windows требуют проверки на целевой машине. Реальные Resend и LiqPay не вызывались.
