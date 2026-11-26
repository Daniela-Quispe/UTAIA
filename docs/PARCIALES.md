# Evaluación por parciales

El libro de Moodle de los cursos **LAB-AGIL** y **LAB-ARQ** tiene dos categorías de 10 puntos. Cada una contiene ACD (4 puntos), APE (3 puntos) y aprendizaje autónomo (3 puntos). El total del curso promedia ambas categorías con pesos iguales. Los cuatro exámenes son tareas Moodle de calificación docente, dos por parcial. Las actividades originales conservan su calificación y su escala. Moodle distribuye 1,50 puntos de aporte entre cada pareja de actividades APE, aunque su escala original sea distinta.

UTAIA obtiene el árbol real con `core_grades_get_grade_tree` y las escalas, calificaciones y ponderaciones con `gradereport_user_get_grade_items`. El token sigue limitado a las funciones de lectura autorizadas. El backend convierte cada nota en su aporte mediante la escala y el peso relativo dentro del componente. Un cero registrado se incluye. Si faltan notas con peso positivo, UTAIA muestra el subtotal y el parcial pendiente. La nota final requiere dos parciales completos. Moodle puede mostrar un total provisional al agregar únicamente notas disponibles.

## Uso

1. Abre [UTAIA](http://127.0.0.1:5189) y entra con **docente-lab@utaia.demo**. Usa **Sincronizar con Moodle** en Vista general, Mis cursos, Calificaciones o el perfil de un estudiante.
2. En Calificaciones, elige un curso y un estudiante. Los desplegables muestran la nota Moodle, su escala, el aporte máximo y el estado por actividad. El libro permite filtrar por parcial, componente y estado.
3. En el perfil, usa **Analizar con UTAIA Assistant** para preguntar por una nota, comparar parciales o preparar un informe. En el análisis grupal puedes consultar resultados por actividad.

## Acceso al laboratorio

En [Moodle](http://127.0.0.1:8080/login/index.php), Elena Vega usa el identificador **docente-lab**. En ambos sistemas tiene los dos cursos ficticios asignados. Cada contraseña se conserva localmente en un archivo privado. Desde la raíz de UTAIA, ejecuta en PowerShell 7 el comando correspondiente en una terminal de confianza.

~~~powershell
(Get-Content -LiteralPath ./.runtime/moodle-teacher.secret -Raw).Trim() | Set-Clipboard
(Get-Content -LiteralPath ./.runtime/utaia-teacher.secret -Raw).Trim() | Set-Clipboard
~~~

Para administración, Moodle usa **admin** y el archivo **.runtime/moodle-admin.secret**. UTAIA usa **admin@utaia.demo** y proporciona la contraseña inicial mediante **scripts/demo-password.ps1**.

## Integración

- **GET /api/cursos/{id}/evaluacion** devuelve parciales, desglose, ranking, proyección y resultados de estudiantes y actividades. Admite **studentId**, **part**, **component**, **state**, **target** y **below**.
- **GET /api/cursos/{id}/evaluacion/comparar** compara los nombres **student** y **against** dentro del curso, o compara el curso activo con **otherCourse**. Cuando hay varias coincidencias, devuelve las opciones autorizadas.
- **POST /api/cursos/{id}/sincronizar** encola la sincronización del curso. **GET /api/cursos/{id}/sincronizaciones/{runId}** devuelve el avance y el resultado. YARP dirige ambas rutas al servicio Moodle y el servicio valida el curso contra la cuenta autenticada.
- Las categorías se guardan como una estructura aditiva en **Evaluations**. La huella del contenido detecta sincronizaciones sin cambios y conserva la última estructura en una importación parcial.

La migración del laboratorio está en **infrastructure/moodle/evaluation-lab.php**. Restringe la ejecución a la base de laboratorio. Las ejecuciones repetidas conservan las calificaciones de las actividades ya configuradas.
