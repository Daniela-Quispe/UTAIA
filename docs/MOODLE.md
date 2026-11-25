# Moodle

## Instancia autorizada

Habilita servicios web y REST. Crea un servicio restringido a una cuenta técnica y a los cursos aprobados. Admite **core_webservice_get_site_info**, **core_course_get_courses** y **core_enrol_get_enrolled_users**. Para contenidos, notas, finalización y entregas habilita las funciones opcionales que aparecen en la pantalla de configuración. La verificación consulta las funciones anunciadas y realiza una lectura de cursos. Los errores se muestran sin credenciales.

Las fotos se consultan mediante el backend con una ruta oficial de usuario en la instancia permitida. Cuando el perfil no tiene una foto autorizada o Moodle la rechaza, se muestran las iniciales. Los endpoints de herramientas y los vínculos del navegador nunca entregan el token técnico. UTAIA registra progreso, duración, errores y conserva los datos útiles ante fallos parciales. Los períodos se derivan de fechas oficiales o se asignan desde administración.

## Laboratorio Windows

Los cursos **LAB-AGIL** y **LAB-ARQ** incluyen categorías Moodle de evaluación por parciales. El servicio autorizado expone **core_grades_get_grade_tree** y **gradereport_user_get_grade_items**. Consulta [parciales y acceso docente](PARCIALES.md).

Los archivos **infrastructure/moodle/install.php** y **seed.php** crean una instalación de prueba con Moodle 4.5, PHP 8.3 y MariaDB 10.11. Usa un directorio nuevo del proyecto para las distribuciones oficiales. Inicializa MariaDB en un directorio exclusivo y ejecútala con **--bind-address=127.0.0.1 --port=33308**. Usa **infrastructure/moodle/setup-local.ps1** con los parámetros **-MoodleRoot**, **-PhpHome** y **-MariaHome**. La instancia levanta su servidor web de laboratorio en el puerto 8080.

La contraseña generada del administrador de Moodle y el token de servicio están en **.runtime/moodle-admin.secret** y **.runtime/moodle-token.secret**. No se incluyen en Git. El conector solo consume REST. El inicializador usa APIs de Moodle para cargar un laboratorio aislado con estudiantes y avatares ficticios.

En un proceso Windows restringido, PHP puede comunicar permisos insuficientes desde sus comprobaciones de metadatos aunque una operación de lectura o escritura esté permitida. El parámetro **-RestrictedWindowsWriteProbe** aplica a la copia de laboratorio una comprobación mediante la operación de archivo real. El propósito del parámetro es adaptar ese entorno de desarrollo. Usar Moodle oficial sin ese parámetro fuera de este entorno.

Documentación principal. [Servicios externos de Moodle](https://moodledev.io/docs/apis/subsystems/external).
