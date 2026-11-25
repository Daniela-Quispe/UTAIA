# Decisiones de arquitectura

- El navegador usa un origen para la interfaz y la API. Los procesos internos y las credenciales son privados.
- El conector Moodle usa el servicio web REST oficial y una URL fijada o permitida por el operador. Importa snapshots identificados por el sitio, conserva registros ante errores parciales y distingue disponibilidad por fuente.
- El modelo local recibe únicamente el contexto de la consulta y respuestas acotadas de herramientas académicas. Cada herramienta aplica la autorización del usuario otra vez en la API.
- La nota oficial importada de Moodle se muestra por separado. UTAIA excluye datos ausentes y normaliza indicadores deterministas a diez. Las actividades con escalas cualitativas quedan fuera del promedio estimado.
- SQLite facilita la verificación local autónoma cuando no hay instancia SQL Server. El proveedor de SQL Server y la configuración por servicio se mantienen para despliegues con esa infraestructura.
