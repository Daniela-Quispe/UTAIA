# Arquitectura y API

~~~mermaid
flowchart LR
    A[React y TypeScript] -->|HTTPS| T[Caddy]
    T --> G[Gateway .NET 10 y YARP]
    G --> I[Identidad]
    G --> D[Académico]
    G --> M[Integración Moodle]
    G --> L[Alertas]
    G --> R[Informes]
    G --> U[Auditoría]
    M -->|REST oficial| P[Moodle]
    D --> F[FastAPI y LangGraph]
    F -->|GET autorizado| G
    F --> Q[Ollama local]
~~~

El binario de ASP.NET Core 10 ofrece perfiles de identidad, académico, Moodle, alertas, informes y auditoría. Cada perfil publica sus rutas y se puede desplegar en un proceso propio. Identidad inicializa el esquema y el ambiente local inicial. El perfil Moodle gestiona la cola y sirve las fotos autorizadas. YARP valida firma, vencimiento y rol antes de reenviar. Cada módulo vuelve a validar sesión y acceso. Caddy termina TLS en Compose. Para desarrollo también se puede servir React desde el binario de la API.

~~~mermaid
sequenceDiagram
    actor Docente
    participant API as UTAIA API
    participant IA as LangGraph
    participant Modelo as Ollama
    Docente->>API: Pregunta y curso
    API->>API: Valida sesión, rol y curso
    API->>IA: Consulta con contexto y JWT
    IA->>Modelo: Selección estructurada
    IA->>API: GET de herramienta con JWT docente
    API-->>IA: Evidencia y fecha de datos
    IA->>Modelo: Interpretación de evidencia
    IA-->>API: Hechos, inferencias y recomendaciones
    API->>API: Auditoría y conversación
    API-->>Docente: Respuesta con fuentes y gráficos
~~~

## Persistencia y contratos

El servicio académico aloja el flujo experimental de planes y el buzón simulado. Utiliza la base académica, la lectura autenticada de Moodle, FastAPI y Qwen3, el renderizador PDF compartido y la bitácora existente. [Contratos, privacidad y flujo de planes](PLANES_ESTUDIO.md).

**Identidad** almacena cuentas y sesiones revocables. **Académico** almacena cursos, estudiantes, matrículas, asignaciones, ítems, notas, seguimiento, conversaciones y recomendaciones. **Moodle** almacena conexión cifrada y ejecuciones. **Alertas**, **Informes** y **Auditoría** almacenan reglas/evidencias, snapshots de PDF y eventos respectivamente.

El acceso cruzado a contextos EF Core aún existe en la verificación de sesiones, consultas de alcance, informes, auditoría y escritura de importaciones. El aislamiento futuro debe mover los datos necesarios a contratos internos y asignar credenciales SQL por responsabilidad. Ejecuta una sola instancia del trabajador Moodle para administrar la cola de sincronizaciones.

Las llaves Moodle se identifican por sitio y por identificador externo. La matrícula e ítem usan índices con alcance del curso. Las fechas se almacenan en UTC. Los indicadores aplican normalización a diez y separan la calificación oficial de Moodle. El progreso usa estados confirmados y expone el número de registros esperados.

| API | Acceso |
|---|---|
| **/api/auth/** y **/api/usuarios** | Sesión y gestión de usuarios. Las asignaciones exigen rol administrativo. |
| **/api/cursos/** | Curso autorizado, estudiantes, seguimiento, foto, indicadores, calificaciones y analítica. |
| **/api/moodle/** | Configuración y capacidades, sincronización manual y automática, historial. Administrador. |
| **/api/cursos/{id}/sincronizar** | Sincronización idempotente para docentes con asignación y administradores. La ruta se sirve en el módulo Moodle. |
| **/api/cursos/{id}/evaluacion** | Calificaciones, aportes, parciales, proyección y resultados derivados. |
| **/api/cursos/{id}/evaluacion/evidencias** | Datos autorizados para responder por curso, estudiante, parcial y componente. |
| **/api/agente/consultas/flujo** | Flujo NDJSON con progreso y respuesta verificada. Conserva el contexto de la conversación. |
| **/api/cursos/{id}/alertas** | Señales, umbrales, evidencias y actualización por docente con curso autorizado. |
| **/api/agente/** | Disponibilidad, consulta local, conversaciones protegidas por propietario. |
| **/api/cursos/{id}/recomendaciones** | Propuestas justificadas y estados de revisión. |
| **/api/informes/{id}** | Vista previa y descarga protegidas por curso. |
| **/api/auditoria** | Eventos paginados. Administrador. |

## Despliegue

~~~mermaid
flowchart LR
    Browser[Navegador] -->|HTTPS 8443| Caddy[Caddy]
    subgraph Runtime[Red interna de Docker Compose]
      Caddy --> Gateway[YARP 5190]
      Gateway --> Identity[Identidad 5187]
      Gateway --> Academic[Académico 5187]
      Gateway --> Moodle[Integración Moodle 5187]
      Gateway --> Ops[Alertas, informes y auditoría 5187]
      Identity --> SQL[(SQL Server 1433)]
      Academic --> SQL
      Moodle --> SQL
      Ops --> SQL
      Academic --> Agent[FastAPI 8000]
      Agent --> Gateway
      Agent --> Ollama[Ollama 11434]
    end
    Moodle -->|REST autorizado| LMS[Moodle]
~~~

En el perfil Windows con **-Distributed**, YARP escucha en el puerto público elegido. Los seis módulos se asignan a puertos consecutivos y usan el directorio de datos elegido. Los esquemas SQL se documentan en [DATOS](DATOS.md). Cada servicio en modo de demostración publica sus propias rutas en **/api/openapi/v1.json** y la interfaz Swagger en **/api/docs**. Para consultar un único catálogo OpenAPI con todas las rutas, inicia el perfil local sin **-Distributed**.

Las lecturas usan **GET** y la paginación acepta **page** y **size** donde corresponde. Las escrituras principales son **POST /api/auth/login**, **PUT /api/moodle/configuracion**, **POST /api/moodle/sincronizar**, **POST /api/agente/consultas**, **POST /api/cursos/{id}/informes** y **PATCH /api/recomendaciones/{id}/estado**. La sincronización devuelve **202** e indica el recurso donde se consulta la ejecución. Un usuario ausente recibe **401** y un usuario autenticado fuera del ámbito recibe **403**. El error de API usa el formato Problem Details.

El perfil de producción requiere una conexión SQL por módulo y restringir el acceso al puerto interno. Conserva juntos los respaldos de las bases y del anillo de claves de Data Protection. Antes de restaurar, detén los escritores locales y restaura en una infraestructura de prueba.

Referencias técnicas. [JWT en ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0) · [LangGraph](https://docs.langchain.com/oss/python/langgraph/overview) · [Ollama](https://docs.ollama.com/capabilities/structured-outputs).
## Notificaciones y SMTP

El servicio académico conserva la propiedad de los planes, la comprobación de matrícula y la aprobación. Gestiona el correo en el mismo contexto para reservar intentos con el token de concurrencia de cada versión. Esta decisión permite conservar los seis servicios existentes. YARP exige rol administrativo para **/api/correo** y el servicio vuelve a validarlo. El contenedor académico es el único que recibe las credenciales de Gmail. El asistente usa un resumen de solo lectura a través del gateway. [Contrato de correo](SMTP.md).
