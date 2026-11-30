# مخطط السجلات الموحد (Structured JSON Logging Schema)

كل خدمة تكتب سطراً واحداً بصيغة JSON لكل حدث مع الحقول الموحدة التالية 

| الحقل | النوع | مطلوب | الوصف |
|---|---|---|---|
| 	Timestamp | string (ISO-8601 UTC) | نعم | وقت وقوع الحدث |
| level | string | نعم | مستوى السجل (Information، Warning، Error، إلخ) |
| service | string | نعم | اسم الخدمة أو النسخة المأخوذ من متغير البيئة (مثل pp1، pp2، pp3، order-worker) |
| message | string | نعم | نص رسالة الحدث |
| correlation_id | string \| null | اختياري | معرّف تتبع الطلب أو الرسالة عند توفره |
| order_id | string \| null | اختياري | معرّف الطلب عند توفره |
| user_id | string \| null | اختياري | معرّف المستخدم عند توفره |
| exception | string \| null | اختياري | تفاصيل الاستثناء عند حدوث خطأ أو  |