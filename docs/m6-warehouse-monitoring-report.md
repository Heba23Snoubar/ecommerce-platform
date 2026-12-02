# تقرير إنجاز المتطلب M6 — Monitoring & Observability

## 1. الهدف

تم تنفيذ متطلبات المراقبة وقابلية الملاحظة الخاصة بخدمة `WarehouseServiceJava`.

يهدف التنفيذ إلى جعل رحلة الطلب قابلة للتتبع من التطبيق الرئيسي إلى خدمة Warehouse، مع إنتاج سجلات منظمة بصيغة JSON تحتوي على معلومات تشخيصية موحدة، ومنع انتقال أو تسرب سياق طلب إلى طلب آخر.

يشمل التنفيذ:

- تفعيل Structured JSON Logging.
- تعريف خدمة Warehouse باسم `warehouse`.
- استقبال `Correlation ID` من نداءات gRPC.
- تمرير `Correlation ID` داخل سياق معالجة الطلب.
- تضمين `Correlation ID` داخل سجلات Warehouse.
- تنظيف `MDC` بعد انتهاء كل نداء.
- التحقق من التتبع من Application إلى Warehouse.
- عدم تسجيل الرموز السرية أو كلمات المرور أو محتوى الطلب كاملًا.

---

## 2. نطاق التنفيذ

### M6-1 — Structured JSON Logging

**الحالة: مكتملة**

تم تفعيل السجلات المنظمة في خدمة Warehouse باستخدام إعدادات Spring Boot المدمجة:

```yaml
logging:
  structured:
    format:
      console: logstash
    json:
      add:
        service: warehouse
```

تنتج الخدمة سجلات بصيغة JSON تحتوي على معلومات مثل:

- وقت الحدث.
- مستوى السجل.
- الرسالة.
- اسم الخدمة.
- اسم Logger.
- رقم الخيط.
- `correlation_id` عند توفره.
- تفاصيل الاستثناء عند الحاجة.

تمت إضافة القيمة الثابتة التالية إلى سجلات Warehouse:

```json
"service": "warehouse"
```

مثال على سجل Warehouse:

```json
{
  "@timestamp": "2026-11-30T21:07:27.741Z",
  "message": "Processing gRPC reserve reservationId=614181e6-0806-4779-bfc7-ef4db46737fb itemsCount=1",
  "logger_name": "com.ecommerce.warehouse.grpc.WarehouseGrpcService",
  "thread_name": "grpc-default-executor-0",
  "level": "INFO",
  "correlation_id": "0HNQF3LQSH860:00000007",
  "service": "warehouse"
}
```

### M6-2 — Correlation ID Server Interceptor

**الحالة: مكتملة**

تم تنفيذ Server Interceptor في الملف:

```text
src/WarehouseServiceJava/src/main/java/com/ecommerce/warehouse/grpc/CorrelationIdServerInterceptor.java
```

يقوم الـ Interceptor بالخطوات التالية:

1. قراءة `x-correlation-id` من Metadata الخاصة بنداء gRPC.
2. استخدام قيمة افتراضية عند عدم توفر المعرّف.
3. وضع المعرّف داخل gRPC `Context`.
4. وضع المعرّف داخل `MDC` باستخدام المفتاح `correlation_id`.
5. إعادة تفعيل قيمة `MDC` أثناء تنفيذ callbacks الخاصة بـ gRPC.
6. حفظ القيمة السابقة عند الحاجة.
7. تنظيف قيمة `MDC` بعد انتهاء كل callback.
8. منع انتقال `Correlation ID` من طلب إلى طلب آخر.

المفتاح المستخدم في Metadata:

```java
public static final String CORRELATION_HEADER = "x-correlation-id";
```

والمفتاح المستخدم في السجلات:

```java
public static final String MDC_KEY = "correlation_id";
```

يتم تنظيف القيمة بعد انتهاء المعالجة باستخدام `finally`، مما يمنع تسرب معرف طلب سابق إلى Thread أو طلب لاحق.

### M6-3 — تمرير Correlation ID من Application إلى Warehouse

**الحالة: مكتملة**

يتم إنشاء أو استقبال `Correlation ID` في التطبيق الرئيسي بواسطة Middleware خاص بطلبات HTTP، ثم يتم تمريره إلى Warehouse عبر gRPC Metadata.

الملف المسؤول عن تمرير المعرّف:

```text
src/AppService/Infrastructure.Warehouse/CorrelationIdGrpcInterceptor.cs
```

مسار التتبع:

```text
Client Request
    ↓
Application HTTP Middleware
    ↓
Application Service
    ↓
gRPC Client Interceptor
    ↓
x-correlation-id Metadata
    ↓
Warehouse Server Interceptor
    ↓
Warehouse MDC
    ↓
Warehouse JSON Log
```

### M6-4 — Warehouse Metrics باستخدام Actuator وMicrometer

**الحالة: اختيارية وغير مطلوبة ضمن نطاق التنفيذ الأساسي**

لم تكن إضافة Metrics باستخدام Actuator وMicrometer شرطًا أساسيًا لإكمال بنود M6 الخاصة بـ Structured Logging وCorrelation ID.

---

## 3. الملفات المرتبطة بالتنفيذ

### خدمة Warehouse

```text
src/WarehouseServiceJava/src/main/resources/application.yml
src/WarehouseServiceJava/src/main/java/com/ecommerce/warehouse/grpc/CorrelationIdServerInterceptor.java
src/WarehouseServiceJava/src/main/java/com/ecommerce/warehouse/grpc/WarehouseGrpcService.java
src/WarehouseServiceJava/pom.xml
```

### التطبيق الرئيسي

```text
src/AppService/Shared/Middleware/CorrelationIdMiddleware.cs
src/AppService/Infrastructure.Warehouse/CorrelationIdGrpcInterceptor.cs
src/AppService/Infrastructure.Warehouse/DependencyInjection.cs
```

---

## 4. حماية المعلومات الحساسة

تم الالتزام بعدم تسجيل المعلومات الحساسة داخل السجلات.

لا يتم تسجيل:

- `Authorization` Header.
- Access Tokens.
- Refresh Tokens.
- كلمات المرور.
- جميع HTTP Headers.
- محتوى الطلب كاملًا.

يتم تسجيل المعلومات اللازمة للتشخيص فقط، مثل:

- اسم الخدمة.
- نوع الحدث.
- رقم الحجز أو الطلب.
- عدد العناصر.
- `Correlation ID`.
- تفاصيل الاستثناء عند الحاجة.

يحقق ذلك توازنًا بين قابلية التشخيص وحماية بيانات المستخدمين.

---

## 5. خطوات تشغيل النظام

من جذر المشروع:

```powershell
cd C:\Projects\ecommerce-platform
```

تشغيل النظام:

```powershell
docker compose up -d --build
```

التحقق من حالة الخدمات:

```powershell
docker compose ps
```

يجب التأكد من تشغيل الخدمات التالية:

```text
warehouse
warehouse-db
app1
app2
app3
nginx
frontend
```

ويجب أن تكون قواعد البيانات في حالة `healthy` عند توفر healthcheck لها.

---

## 6. اختبار تشغيل خدمة Warehouse

عرض سجلات الخدمة:

```powershell
docker compose logs -f warehouse
```

يجب أن تظهر رسائل مشابهة لما يلي:

```text
Started WarehouseApplication
```

كما يجب ظهور رسائل تهيئة قاعدة البيانات وgRPC، مثل:

```text
Successfully validated migration
Schema is up to date
Initialized JPA EntityManagerFactory
Registered gRPC service
```

للتحقق من أن منفذ gRPC يعمل، يتم التأكد من إعداد الخدمة على المنفذ:

```text
8080
```

---

## 7. تجهيز بيانات المخزون للاختبار

لضمان إمكانية اختبار عملية الحجز، يجب تجهيز كمية مخزون للمنتجات المتاحة.

يمكن عرض المنتجات المتاحة من قاعدة بيانات التطبيق:

```powershell
docker compose exec -T app-db psql -At -U postgres -d appdb -c 'SELECT "Id" FROM products."Products" WHERE "IsAvailable" = true;'
```

إضافة مخزون لمنتج محدد:

```powershell
docker compose exec warehouse-db psql -U postgres -d warehousedb -c "INSERT INTO public.stocks (product_id, quantity) VALUES ('<PRODUCT_ID>', 100) ON CONFLICT (product_id) DO UPDATE SET quantity = EXCLUDED.quantity;"
```

التحقق من عدد المنتجات التي تحتوي على مخزون:

```powershell
docker compose exec warehouse-db psql -At -U postgres -d warehousedb -c "SELECT COUNT(*) FROM public.stocks;"
```

عرض المخزون:

```powershell
docker compose exec warehouse-db psql -U postgres -d warehousedb -c "SELECT product_id, quantity FROM public.stocks;"
```

> يجب استبدال `<PRODUCT_ID>` بمعرّف منتج صالح من قاعدة بيانات التطبيق.

---

## 8. اختبار الطلب من البداية إلى النهاية

يتم تنفيذ اختبار عملي باتباع الخطوات التالية:

1. تشغيل النظام كاملًا باستخدام Docker Compose.
2. فتح واجهة المتجر:

   ```text
   http://localhost:3000
   ```

3. تسجيل الدخول بحساب Customer.
4. فتح صفحة المنتجات.
5. اختيار منتج متاح.
6. إضافة المنتج إلى السلة.
7. تحديد الكمية المطلوبة.
8. الضغط على `Place order`.
9. التأكد من نجاح تسجيل الطلب.
10. متابعة سجلات Warehouse في نافذة PowerShell منفصلة.

أثناء تنفيذ الطلب:

```powershell
docker compose logs -f warehouse
```

يجب أن يظهر سجل مشابه لما يلي:

```json
{
  "message": "Processing gRPC reserve reservationId=... itemsCount=1",
  "level": "INFO",
  "correlation_id": "0HNQF3LQSH860:00000007",
  "service": "warehouse"
}
```

---

## 9. اختبار Correlation ID

بعد تنفيذ الطلب، يتم البحث عن المعرّف في سجلات Warehouse:

```powershell
docker compose logs --since=5m warehouse | Select-String "correlation_id"
```

بعد الحصول على قيمة المعرّف، يتم البحث عنه في سجلات Application:

```powershell
$CorrelationId = "<CORRELATION_ID>"; docker compose logs --since=2h app1 app2 app3 | Select-String -SimpleMatch $CorrelationId
```

ثم البحث عنه في سجلات Warehouse:

```powershell
docker compose logs --since=2h warehouse | Select-String -SimpleMatch $CorrelationId
```

النتيجة المطلوبة هي ظهور القيمة نفسها في Application وWarehouse:

```text
Application: correlation_id=<CORRELATION_ID>
Warehouse:   correlation_id=<CORRELATION_ID>
```

ظهور القيمة نفسها يثبت أن الطلب تم تتبعه من التطبيق إلى Warehouse باستخدام معرف واحد.

---

## 10. اختبار عدم تسرب Correlation ID

يتم تنفيذ طلبين متتاليين، ثم مقارنة المعرّفات الظاهرة في السجلات.

يجب أن يكون لكل طلب معرّف مستقل:

```text
Request 1: correlation_id=<ID_1>
Request 2: correlation_id=<ID_2>
```

ويجب ألا يظهر معرّف الطلب الأول داخل سجل الطلب الثاني.

يتم تحقيق ذلك من خلال تنظيف `MDC` بعد كل نداء gRPC داخل كتلة `finally`:

```java
finally {
    MDC.remove(MDC_KEY);
}
```

كما يتم حفظ القيمة السابقة وإعادتها أثناء callbacks، مما يمنع تلوث السياق بين الطلبات.

---

## 11. نتائج الاختبار

تم التحقق من النتائج التالية:

- تشغيل خدمة Warehouse بنجاح.
- تشغيل قاعدة بيانات Warehouse بنجاح.
- تطبيق Flyway migrations بنجاح.
- تشغيل خادم gRPC على المنفذ `8080`.
- تسجيل الطلب بنجاح من خلال التطبيق.
- وصول نداء gRPC إلى Warehouse.
- ظهور السجلات بصيغة JSON.
- ظهور `service=warehouse`.
- ظهور `correlation_id` داخل سجل Warehouse.
- تمرير نفس `Correlation ID` من Application إلى Warehouse.
- تنظيف `MDC` بعد انتهاء الطلب.
- عدم تسجيل Authorization Tokens أو البيانات الحساسة.
- إمكانية تتبع الطلب من Application إلى Warehouse باستخدام معرف واحد.

---

## 12. حالة المهام

| المهمة | الحالة |
|---|---|
| M6-1 — Structured JSON Logging | مكتملة |
| M6-2 — gRPC Correlation ID Interceptor | مكتملة |
| M6-3 — End-to-End Correlation ID Verification | مكتملة |
| M6-4 — Warehouse Metrics باستخدام Actuator وMicrometer | اختيارية وغير مطلوبة |

---

## 13. خلاصة العرض أمام المشرف

يمكن شرح التنفيذ بالشكل التالي:

> قمنا بتفعيل Structured JSON Logging في خدمة Warehouse، وأضفنا اسم الخدمة داخل كل سجل. عند وصول طلب إلى التطبيق يتم إنشاء Correlation ID أو استقبال المعرّف الموجود مسبقًا، ثم يتم تمريره إلى Warehouse عبر Metadata الخاصة بـ gRPC باستخدام المفتاح `x-correlation-id`. يقوم ServerInterceptor في Warehouse بقراءة القيمة ووضعها في `MDC` باسم `correlation_id`، وبالتالي تظهر القيمة داخل سجل JSON. بعد انتهاء الطلب يتم تنظيف `MDC` داخل `finally` لمنع انتقال المعرّف إلى طلب آخر. تم اختبار ذلك بتنفيذ طلب فعلي من واجهة المتجر، ثم البحث عن نفس Correlation ID في سجلات التطبيق وWarehouse وإثبات أن الطلب تم تتبعه من البداية إلى النهاية.
