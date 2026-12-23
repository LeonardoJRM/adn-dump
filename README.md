# ADN Backup Manager

Herramienta de escritorio Windows (C# / .NET 8 WinForms) para gestionar y automatizar respaldos de bases de datos MariaDB/MySQL de **ADN**.

## Características

- **Doble modo de ejecución**:
  - **Sin argumentos**: interfaz gráfica en modo oscuro protegida con inicio de sesión para soporte.
  - **`--run` / `/run`**: ejecución silenciosa para el Programador de Tareas de Windows (`exit code 0` si OK, `1` si hubo error).
- **Conexión y selección granular de DBs**: autodetección de `mysql.exe` / `mysqldump.exe`, prueba de conexión y selector por base de datos (*Completa*, *Solo estructura* o *Excluir*).
- **Opciones SQL**:
  - Quitar cláusula `DEFINER` de vistas, triggers, procedimientos, funciones y eventos en *streaming*.
  - Incluir u omitir `CREATE DATABASE` / `USE` (`--databases`).
- **Compresión `.zip` nativa** (sin depender de 7-Zip), destino secundario opcional y retención por cantidad de copias o días.
- **Programador de Tareas integrado** (diaria, semanal o cada X horas) con elevación automática (`requireAdministrator`).
- **Actualizaciones automáticas desde GitHub Releases** (`LeonardoJRM/adn-dump`).

## Cómo publicar una nueva versión (Auto-Update)

1. Actualiza `<Version>` en `ADNBackup.csproj` (ej. `1.1.0`).
2. Haz commit y crea un tag con el mismo número:
   ```bash
   git tag v1.1.0
   git push origin main --tags
   ```
3. GitHub Actions compila automáticamente `ADNBackup.exe` (`win-x64`, self-contained) y lo publica en **GitHub Releases**.
4. Los clientes reciben el aviso de actualización dentro de la app y se actualizan en un clic.
