# المراقبة: Prometheus وGrafana

| الخدمة | العنوان | الدخول |
|---|---|---|
| Grafana | http://localhost:3001 | المستخدم `GRAFANA_ADMIN_USER` وكلمة المرور `GRAFANA_ADMIN_PASSWORD` من ملف `.env` |
| Prometheus | http://localhost:9090 | بلا دخول (متاح من الجهاز نفسه فقط) |
| مقاييس RabbitMQ | http://localhost:15692/metrics | من الجهاز نفسه فقط |

- التشغيل: `docker compose up -d prometheus grafana`
- الأهداف تظهر في http://localhost:9090/targets (مقاييس التطبيق تظهر بعد تنفيذ M2)
- لا كلمة مرور في أي ملف مرفوع: القيم في `.env` فقط، و`.env.example` يحوي قيماً وهمية