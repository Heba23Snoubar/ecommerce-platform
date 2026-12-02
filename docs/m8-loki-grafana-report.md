# M8 — Centralized Logs Search with Loki and Grafana

## الهدف

تمكين البحث عن طلب واحد باستخدام `Correlation ID` من لوحة Grafana، بدلًا من فتح سجلات كل حاوية بشكل منفصل.

## النتيجة

تم تنفيذ المتطلب بنجاح والتحقق منه عمليًا.

تم تتبع الطلب نفسه باستخدام المعرّف التالي:

```text
04472c7907a75db7c07ee8f50b30e7a8
```

وظهرت سجلات من ثلاث خدمات:

```text
nginx → app2 → warehouse
```

كما أعاد طلب إنشاء الطلب الحالة:

```text
HTTP 201 Created
```

---

## بنود التنفيذ

### M8-1 — تمرير وتسجيل `X-Correlation-ID` في Nginx

**الحالة: مكتمل**

تم تحديث `nginx/nginx.conf` بحيث:

- يستخدم قيمة `X-Correlation-ID` القادمة مع الطلب.
- يستخدم `$request_id` إذا لم يرسل العميل قيمة للمعرّف.
- يمرر المعرّف إلى Application عبر `proxy_set_header X-Correlation-ID`.
- يسجل الطلب بصيغة JSON.
- يضيف الحقل `correlation_id` إلى سجل Nginx.

مثال سجل Nginx الناتج:

```json
{
  "service": "nginx",
  "request": "POST /api/v1/orders HTTP/1.1",
  "status": 201,
  "correlation_id": "04472c7907a75db7c07ee8f50b30e7a8"
}
```

### M8-2 — إضافة Loki وPromtail

**الحالة: مكتمل**

تمت إضافة الخدمتين إلى `docker-compose.yml`:

- `loki` باستخدام صورة `grafana/loki:3.2.1`.
- `promtail` باستخدام صورة `grafana/promtail:3.2.1`.

تم إعداد Promtail لكي:

- يكتشف حاويات Docker.
- يقرأ سجلات الحاويات من Docker socket وملفات سجلات Docker.
- يرسل السجلات إلى Loki.
- يستخرج الحقول مثل `service` و`level` و`correlation_id` عند توفرها.
- يستخدم `compose_service` كوسم للخدمة عند الحاجة إلى تحديد مصدر السجل.

الملفات المرتبطة:

```text
docker-compose.yml
monitoring/loki/loki-config.yml
monitoring/promtail/promtail-config.yml
```

تم التحقق من جاهزية Loki باستخدام:

```powershell
Invoke-RestMethod "http://localhost:3100/ready"
```

ويجب أن يعيد:

```text
ready
```

### M8-3 — إضافة Loki إلى Grafana

**الحالة: مكتمل**

تمت إضافة مصدر بيانات Loki عبر ملف provisioning:

```text
monitoring/grafana/provisioning/datasources/loki.yml
```

مصدر البيانات يستخدم:

```text
http://loki:3100
```

ويمكن استخدام Loki من:

```text
Grafana → Explore → Loki
```

### M8-4 — التحقق من ظهور ثلاث خدمات بمعرّف واحد

**الحالة: مكتمل**

تم تنفيذ طلب إنشاء طلب من واجهة الويب، وكانت النتيجة `201`.

المعرّف المستخدم في الاختبار:

```text
04472c7907a75db7c07ee8f50b30e7a8
```

السجلات التي تم الحصول عليها:

1. **Nginx**

```json
{
  "service": "nginx",
  "status": 201,
  "correlation_id": "04472c7907a75db7c07ee8f50b30e7a8"
}
```

2. **Application — app2**

```json
{
  "service": "app2",
  "correlation_id": "04472c7907a75db7c07ee8f50b30e7a8",
  "message": "Published order.created for order fc8dc769-0412-47db-a62b-558b60393423"
}
```

3. **Warehouse**

```json
{
  "service": "warehouse",
  "correlation_id": "04472c7907a75db7c07ee8f50b30e7a8",
  "message": "Processing gRPC reserve reservationId=fc8dc769-0412-47db-a62b-558b60393423 itemsCount=1"
}
```

---

## خطوات الاختبار المطلوبة

### 1. تشغيل الخدمات

من مجلد المشروع:

```powershell
docker compose up -d
```

التحقق من الحالة:

```powershell
docker compose ps
```

يجب أن تكون الخدمات التالية قيد التشغيل:

```text
nginx
app1
app2
app3
warehouse
loki
promtail
grafana
```

### 2. التحقق من Loki

```powershell
Invoke-RestMethod "http://localhost:3100/ready"
```

```powershell
Invoke-RestMethod "http://localhost:3100/loki/api/v1/labels"
```

يجب أن تظهر labels مثل:

```text
compose_service
container
level
service
```

### 3. إنشاء طلب من واجهة الويب

1. افتح واجهة الويب.
2. سجّل الدخول.
3. أنشئ فاتورة أو طلبًا جديدًا.
4. انتظر نجاح العملية.
5. تأكد أن الطلب أعاد حالة نجاح، ويفضل `201 Created`.

عند عدم إرسال الواجهة قيمة `X-Correlation-ID`، يقوم Nginx بتوليد قيمة تلقائيًا باستخدام `$request_id`.

### 4. استخراج المعرّف من سجل Nginx

نفّذ مباشرة بعد إنشاء الطلب:

```powershell
docker compose logs --since=2m nginx | Select-String "correlation_id"
```

ابحث عن سجل يحتوي على:

```text
POST /api/v1/orders
```

وانسخ قيمة `correlation_id` منه.

### 5. التحقق من سجلات Application

ضع المعرّف المنسوخ بدل القيمة الموجودة في الأمر التالي:

```powershell
$CorrelationId = "04472c7907a75db7c07ee8f50b30e7a8"; docker compose logs --since=5m app1 app2 app3 | Select-String -SimpleMatch $CorrelationId
```

يجب أن تظهر سجلات من واحدة من خدمات Application، مثل:

```text
app2-1
```

ويجب أن تحتوي على:

```text
correlation_id
```

### 6. التحقق من سجلات Warehouse

```powershell
docker compose logs --since=5m warehouse | Select-String -SimpleMatch $CorrelationId
```

يجب أن يظهر سجل gRPC يحتوي على نفس المعرّف.

### 7. البحث في Loki عبر API

```powershell
$Query = '{compose_service=~"app1|app2|app3|nginx|warehouse"} |= "' + $CorrelationId + '"'; $EncodedQuery = [Uri]::EscapeDataString($Query); Invoke-RestMethod "http://localhost:3100/loki/api/v1/query_range?query=$EncodedQuery&limit=1000&direction=forward"
```

النتيجة المطلوبة:

```text
status = success
resultType = streams
```

### 8. البحث في Grafana

افتح:

```text
http://localhost:3001
```

ثم:

```text
Explore → Loki
```

اختر نطاقًا زمنيًا مناسبًا مثل:

```text
Last 15 minutes
```

واستخدم الاستعلام التالي:

```logql
{compose_service=~"app1|app2|app3|nginx|warehouse"} |= "04472c7907a75db7c07ee8f50b30e7a8"
```

يجب أن تظهر سجلات من:

```text
nginx
app2
warehouse
```

---

## ملاحظة حول استعلام LogQL

الاستعلام الموجود في وصف المهمة هو:

```logql
{service=~".+"} | json | correlation_id="<correlation-id>"
```

سجلات Nginx وWarehouse تحتوي على `service` و`correlation_id` كحقول JSON علوية، لذلك يمكن تحليلها مباشرة باستخدام `json`.

أما سجلات Application في .NET، فتظهر قيم `service` و`correlation_id` داخل خاصية `Scopes` الناتجة عن `BeginScope`. لذلك تم استخدام البحث النصي في Grafana:

```logql
{compose_service=~"app1|app2|app3|nginx|warehouse"} |= "<correlation-id>"
```

هذا الاستعلام يحقق نفس الهدف الوظيفي، وهو البحث عن طلب واحد وإظهار سجلات الخدمات الثلاث باستخدام معرّف واحد.

---

## معيار الإنجاز

تم تحقيق معيار الإنجاز:

- استعلام واحد في Loki/Grafana باستخدام `Correlation ID`.
- سجل Nginx يحمل المعرّف نفسه.
- سجل Application يحمل المعرّف نفسه.
- سجل Warehouse يحمل المعرّف نفسه.
- الطلب الأصلي نجح بالحالة `201`.
- تم التحقق من وصول السجلات إلى Loki.

## الخلاصة

تم إكمال المتطلب M8 بنجاح، وأصبح بالإمكان تتبع الطلب عبر المسار التالي من Grafana:

```text
Nginx → Application → Warehouse
```

باستخدام `Correlation ID` واحد بدلًا من فتح سجلات كل حاوية بشكل منفصل.
