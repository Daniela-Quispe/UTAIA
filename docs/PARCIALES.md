# Evaluación por parciales

Los cursos **LAB-AGIL** y **LAB-ARQ** califican todas sus actividades numéricas de 0 a 10 en Moodle. Cada parcial suma 4 puntos de ACD, 3 de APE y 3 de aprendizaje autónomo. Los dos exámenes de cada parcial aportan hasta 2 puntos cada uno. Dos actividades con el mismo peso en APE o aprendizaje autónomo aportan hasta 1,50 puntos cada una. Tres actividades con el mismo peso aportan hasta 1 punto cada una. Los pesos explícitos de Moodle se conservan.

El aporte al parcial es **(nota Moodle / 10) × aporte máximo** para actividades de 0 a 10. UTAIA obtiene el árbol real con `core_grades_get_grade_tree` y las escalas, notas y ponderaciones con `gradereport_user_get_grade_items`. El conector conserva acceso de solo lectura. Para otras escalas institucionales, el backend calcula el aporte según la posición de la nota entre el mínimo y máximo de origen y muestra la nota original.

Moodle y UTAIA distinguen un cero calificado de una nota pendiente. Un componente o parcial queda pendiente si falta una nota con peso positivo. La nota final promedia los dos parciales completos. En el laboratorio, el complemento local `utaia_evaluation` aplica esa condición al libro de Moodle cuando una calificación cambia. UTAIA muestra también el subtotal disponible.

## Migración del laboratorio

Desde la raíz de UTAIA y con el laboratorio encendido, `./scripts/normalizar-moodle-lab.ps1` valida la instancia, hace un respaldo privado en `.runtime`, instala la política local y convierte las calificaciones existentes. El script conserva las fechas, los estados y las ponderaciones, y opera únicamente sobre los dos cursos ficticios. La sincronización por curso actualiza las escalas y las notas guardadas en UTAIA. Los PDF históricos conservan la escala que tenían al generarse.

La comparación anterior y posterior por REST confirmó **130 notas equivalentes, dos ceros y 14 registros pendientes**. Los tres estudiantes con calificación final en cada curso conservaron su resultado. [Verificación de Moodle](evidencias/escala10-moodle.json).

La prueba desde el navegador sincronizó ambos cursos. En el Examen 1 de Ana Luna, la nota convertida fue 7,46 de 10 y aportó 1,492 de 2. Con un cero temporal, el primer parcial bajó de 6,003 a 4,511 y la nota final de 6,69 a 5,95. Se verificaron la alerta, la respuesta del asistente y el PDF. Al retirar temporalmente la nota, ambos sistemas mostraron el parcial y la nota final pendientes. La prueba restauró 7,46 y confirmó que las actividades no se duplicaron. [Prueba desde la interfaz](evidencias/escala10-ui.json) · [PDF con el cero de prueba](evidencias/escala10-nota-cero.pdf).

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

**infrastructure/moodle/evaluation-lab.php** configura las categorías del laboratorio y crea las actividades nuevas en escala de 10. **infrastructure/moodle/normalize-grades-lab.php** convierte las actividades existentes que requieren el cambio de escala.
