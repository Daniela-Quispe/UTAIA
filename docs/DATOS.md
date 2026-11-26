# Modelo y persistencia

~~~mermaid
erDiagram
  Account ||--o{ Session : mantiene
  Course ||--o{ TeacherCourse : autoriza
  Course ||--o{ Enrollment : registra
  Student ||--o{ Enrollment : participa
  Course ||--o{ Activity : contiene
  Course ||--o| EvaluationSchema : estructura
  Activity ||--o{ ActivityRecord : evalua
  Enrollment ||--o{ ActivityRecord : recibe
  Enrollment ||--o| StudentContact : contacto_protegido
  Enrollment ||--o{ StudyPlan : historial
  Account ||--o{ StudyPlan : revisa
  StudyPlan ||--o{ StudyMailAttempt : registra
  Account ||--o{ SmtpCheck : ejecuta
  Course ||--o{ AlertRule : configura
  AlertRule ||--o{ Alert : genera
  Course ||--o{ Recommendation : justifica
  Course ||--o{ Report : documenta
  Conversation ||--o{ Exchange : conserva
~~~

- La identidad y la sesión guardan hash de contraseña y hash de renovación. Los roles se validan con los valores definidos en el dominio.
- Curso y estudiante se identifican internamente y se enlazan al identificador Moodle más la instancia. El período se obtiene de las fechas disponibles o se configura por curso.
- Matrícula e ítems determinan el alcance. El registro mantiene nota, escala, fecha, estado de entrega y estado de finalización como campos distintos. Los valores desconocidos admiten nulo.
- **Evaluations** guarda el árbol Moodle por curso en **Layout** y su huella de sincronización en **Fingerprint**. Los identificadores de los ítems vinculan cada actividad a los parciales y sus componentes. La migración **0002-AcademicDb.sql** agrega la tabla a bases existentes.
- Alertas conservan tipo, umbral, valor, fecha, estado y evidencia estructurada. Las recomendaciones e informes referencian el curso y opcionalmente al estudiante.
- Consultas y respuestas se guardan por conversación. Las ejecuciones de herramientas registran nombre, alcance, cantidad de evidencias, estado y duración en auditoría.
- El token Moodle se cifra con ASP.NET Core Data Protection. La base y el anillo de claves tienen ciclos de respaldo independientes y ambos se necesitan para restaurar credenciales.
- **StudyPlans.ProtectedApprovedPdf** conserva los bytes del documento aprobado. **StudyMailAttempts** registra por versión y número la reserva, el resultado, la modalidad y el identificador de mensaje. **SmtpChecks** guarda el historial administrativo. La migración **0005-AcademicDb.sql** agrega el esquema de forma aditiva.

[database/migrations](../database/migrations/) contiene el esquema inicial SQL Server generado por EF Core para las seis bases lógicas. Esos archivos se aplican a bases nuevas, cada uno en su base correspondiente. Los datos ficticios se cargan únicamente en modo demo. Los respaldos SQL se realizan con herramientas del motor. Para SQLite, detén los escritores y conserva el directorio completo de datos junto con el anillo de claves antes de usarlo como respaldo.
