# Проєкт «Flare» — Backend

## Правила роботи з Git та Pull Request (PR)
1. **Гілка `main`** — стабільна продакшн-версія. Прямий `git push` заборонено.
2. **Гілка `dev`** — основна гілка розробки та інтеграції фіч.
3. Для кожної нової задачі створюйте окрему гілку від `dev` за шаблоном: `feat/назва` або `fix/назва`.
4. Злиття в `dev` та `main` відбувається виключно через **Pull Request** після Code Review.

## Безпека та змінні середовища
- **ЗАБОРОНЕНО** завантажувати файли `.env`, паролі, токени та ключі API у репозиторій.
- Для локального запуску скопіюйте `.env.example` у `.env` та заповніть своїми даними.

## Запуск інфраструктурних залежностей (PostgreSQL, Redis, RabbitMQ, MinIO)

1. Створіть файл `.env` із шаблону:
   ```bash
   cp .env.example .env
   ```

2. Запустіть усі залежності однією командою:
   ```bash
   docker compose up -d
   ```

3. Перевірте статус та healthchecks контейнерів (усі сервіси мають бути у стані `healthy`):
   ```bash
   docker compose ps
   ```

### Доступи для API / Worker (усередині мережі Docker)
- **PostgreSQL:** `postgres://${POSTGRES_USER}:${POSTGRES_PASSWORD}@postgres:5432/${POSTGRES_DB}`
- **Redis:** `redis://:${REDIS_PASSWORD}@redis:6379/0`
- **RabbitMQ:** `amqp://${RABBITMQ_DEFAULT_USER}:${RABBITMQ_DEFAULT_PASS}@rabbitmq:5672/` (Веб-панель: `http://127.0.0.1:15672`)
- **MinIO (S3):** `http://minio:9000` (Веб-консоль: `http://127.0.0.1:9001`)
