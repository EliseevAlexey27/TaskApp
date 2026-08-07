# Performance evidence

Сценарий `task-list.js` проверяет требование из `DESIGN.md`: `p95 < 200 ms` для первой страницы из 50 задач.

Перед запуском создайте workspace минимум с 10 000 задачами, получите JWT и выполните:

```bash
k6 run \
  -e BASE_URL=http://localhost:8080 \
  -e WORKSPACE_ID=00000000-0000-0000-0000-000000000000 \
  -e ACCESS_TOKEN=replace-me \
  tests/performance/task-list.js
```

Измерения выполняются дважды: после очистки Redis для PostgreSQL-path и после прогрева для cache-hit path. JWT и результаты с персональными данными не коммитятся. Финальные параметры VPS, дата, commit SHA, число строк и результаты p50/p95/p99 должны быть записаны рядом со скриншотом dashboard после production-запуска.
