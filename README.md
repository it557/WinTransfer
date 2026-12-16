# WinTrans

WinTrans es una aplicación de escritorio en español para documentar la configuración de un ordenador Windows y ayudar a preparar otro antes de formatear el equipo original. El mismo `WinTrans.exe` sirve para analizar el ordenador antiguo y para abrir el informe en el nuevo.

## Qué hace

- Recopila el nombre del equipo y del usuario, la versión de Windows y el grupo de trabajo o dominio.
- Detecta adaptadores de red, direcciones IP, máscaras, puertas de enlace, DNS y si la dirección usa DHCP.
- Enumera programas detectados, carpetas compartidas y conexiones o unidades de red disponibles para el usuario actual.
- Muestra la ubicación del escritorio y la información de OneDrive que puede detectar. La ubicación por sí sola no confirma que la sincronización esté completa.
- Guarda un informe JSON para abrirlo en WinTrans y un informe TXT para leerlo, por ejemplo, con el Bloc de notas.
- En el equipo nuevo permite seleccionar un adaptador y configurar IPv4 y DNS mediante DHCP o con valores introducidos manualmente. También permite aplicar un grupo de trabajo. Los cambios se seleccionan y confirman antes de aplicarse.

## Requisitos

Windows 10 u 11 de escritorio. Al abrir WinTrans.exe se comprueba .NET Framework 4.8 o superior. Si falta, se pide permiso para descargar el instalador de Microsoft mediante Windows PowerShell, comprobar su hash SHA-256 y su firma e instalarlo con permisos de administrador. Si Windows pide reiniciar, vuelve a abrir WinTrans después. Sin Internet, instala primero el Runtime desde https://dotnet.microsoft.com/download/dotnet-framework/net48 con el instalador sin conexión. Si ya está instalado, el inicio funciona sin Internet. Las políticas que impiden ejecutar programas en la carpeta temporal pueden bloquear el inicio. No es necesario instalar herramientas de desarrollo para ejecutar el programa. Se necesitan permisos de administrador para aplicar cambios de red o del grupo de trabajo; cambiar este último requiere reiniciar.

## Descarga y configuración directa

[Descargar WinTrans.exe](https://github.com/it557/WinTransfer/releases/latest/download/WinTrans.exe). Evita la versión antigua v1.0.1-1 por una alerta de Microsoft Defender.

Para configurar el propio PC, abre WinTrans como administrador y entra en **Configurar este equipo** sin cargar ningún archivo. Marca solo lo que quieras cambiar. Selecciona el adaptador local y compara los valores actuales con los nuevos en **Revisar cambios…**. Tras confirmar, comprueba el resultado que devuelve Windows. Con DHCP puede tardar en llegar la concesión. Verifica los DNS automáticos y la conectividad por separado.

## Publicaciones

Cada push compila y prueba el proyecto en GitHub Actions. Actions prepara un borrador. El ejecutable se verifica y se publica manualmente.

## Uso

Antes de comenzar, haz una copia independiente de tus archivos y comprueba que puedes abrirla. Conserva el ordenador antiguo hasta verificar los datos y accesos en el nuevo.

1. En el ordenador original, abre `WinTrans.exe` y pulsa **Analizar este equipo**.
2. Pulsa **Guardar informe…** y guarda los archivos JSON y TXT en un USB. Protege el informe: contiene información del usuario y de la red.
3. En el ordenador nuevo, abre el mismo `WinTrans.exe`, pulsa **Abrir informe y restaurar configuración** y selecciona el archivo del USB. Consulta el informe y la lista de programas que necesites reinstalar.
4. Antes de cambiar la configuración del nuevo equipo, puedes analizarlo y guardar un informe propio para disponer de una referencia. WinTrans no tiene una función de deshacer automático.
5. Si necesitas aplicar cambios, abre WinTrans con **Ejecutar como administrador**, entra en **Configurar este equipo**. Selecciona las opciones, revisa el resumen y confirma.
6. Para recuperar un acceso a un servidor o NAS, utiliza la ruta del informe en el Explorador de archivos o la opción de Windows **Conectar a unidad de red**. Windows o el servicio solicitará credenciales si son necesarias.
7. Instala los programas desde sus fuentes originales, inicia sesión en los servicios y comprueba la sincronización del escritorio y los archivos.

Si configuras una IP fija, introduce una dirección disponible y los datos adecuados para la red. WinTrans no reutiliza automáticamente la IP antigua ni comprueba si la nueva está libre. Cambiar la red puede interrumpir la conexión y, si un paso falla, los anteriores podrían haber quedado aplicados. El programa no cambia la configuración IPv6.

## Restaurar configuración

1. En el PC de origen, analiza y guarda un informe nuevo para incluir impresoras y permisos. Si faltan permisos de carpetas, haz otro análisis como administrador y conserva también el primero. Las unidades conectadas pueden variar entre sesiones.
2. En el PC nuevo, abre «Abrir informe y restaurar configuración» y selecciona el JSON de confianza. Pulsa «Restaurar configuración», marca los recursos, elige «Revisar selección» y confirma cada uno. Comprueba los nombres de servidor antes de conectar.
3. En sesión normal puedes conectar unidades con su letra original y agregar impresoras compartidas. Windows gestiona las credenciales. Las conexiones sin letra duran esta sesión. Las letras ocupadas se respetan.
4. Como administrador puedes compartir una carpeta local que elijas, agregar impresoras TCP/IP RAW con el controlador ya instalado y recuperar el nombre de un equipo fuera de dominio. Antes de renombrar, desconecta el PC antiguo y comprueba que el nombre está libre. Reinicia y verifica el nuevo nombre.
5. Copia los archivos por separado antes de compartir. Comprueba todos los permisos SMB de lectura, cambio o control total antes de aceptar. Si Windows no reconoce alguna identidad o regla, configura el recurso manualmente. Revisa los permisos NTFS y prueba el acceso desde otro PC. No se modifican los permisos NTFS ni las directivas de redirección del escritorio.
6. Guarda las tareas pendientes antes de cerrar cada sesión. La lista incluye programas o versiones ausentes. Comprueba la página de prueba de cada impresora. Las impresoras WSD y LPR requieren revisión manual. Los cambios se aplican por separado y pueden quedar parcialmente realizados.

## Límites y privacidad

WinTrans no copia archivos, cuentas, contraseñas, claves de producto ni permisos NTFS. Windows puede pedir un controlador para una impresora compartida. La detección puede ser incompleta: por ejemplo, podrían faltar aplicaciones de Microsoft Store, programas portables o conexiones de otro usuario.

No une equipos a dominios ni los extrae de ellos. En un equipo administrado por una empresa o perteneciente a un dominio, consulta al administrador antes de modificar la configuración.

Se han comprobado la recopilación y la lectura de un informe en el equipo de desarrollo. **Las operaciones de restauración y los cambios reales de IP, DNS y grupo aún no se han probado en un segundo PC**; valídalos primero en un equipo de pruebas con acceso físico y una copia de su configuración.

## Código fuente

Para compilar el lanzador y la aplicación en Windows x64 necesitas .NET Framework 4.8 y NSIS 3.13. Ejecuta en PowerShell desde el repositorio

```powershell
.\build.ps1
```

El script compila WinTrans.cs, empaqueta la aplicación con Launcher.nsi y ejecuta WinTrans.exe --selftest. La prueba comprueba inventario, informes, rutas y permisos de ejemplo sin modificar la configuración. Si falta .NET devuelve un error sin instalar nada.
