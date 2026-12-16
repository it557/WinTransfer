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

Windows con .NET Framework 4.x; se recomienda la versión 4.8. No es necesario instalar herramientas de desarrollo para ejecutar el programa. Se necesitan permisos de administrador para aplicar cambios de red o del grupo de trabajo; cambiar este último requiere reiniciar.

## Uso

Antes de comenzar, haz una copia independiente de tus archivos y comprueba que puedes abrirla. Conserva el ordenador antiguo hasta verificar los datos y accesos en el nuevo.

1. En el ordenador original, abre `WinTrans.exe` y pulsa **Analizar equipo**.
2. Pulsa **Guardar informe** y guarda los archivos JSON y TXT en un USB. Protege el informe: contiene información del usuario y de la red.
3. En el ordenador nuevo, abre el mismo `WinTrans.exe`, pulsa **Abrir informe JSON** y selecciona el archivo del USB. Consulta el informe y la lista de programas que necesites reinstalar.
4. Antes de cambiar la configuración del nuevo equipo, puedes analizarlo y guardar un informe propio para disponer de una referencia. WinTrans no tiene una función de deshacer automático.
5. Si necesitas aplicar cambios, abre WinTrans con **Ejecutar como administrador**, vuelve a cargar el informe y entra en **Preparar equipo nuevo**. Selecciona las opciones, revisa el resumen y confirma.
6. Para recuperar un acceso a un servidor o NAS, utiliza la ruta del informe en el Explorador de archivos o la opción de Windows **Conectar a unidad de red**. Windows o el servicio solicitará credenciales si son necesarias.
7. Instala los programas desde sus fuentes originales, inicia sesión en los servicios y comprueba la sincronización del escritorio y los archivos.

Si configuras una IP fija, introduce una dirección disponible y los datos adecuados para la red. WinTrans no reutiliza automáticamente la IP antigua ni comprueba si la nueva está libre. Cambiar la red puede interrumpir la conexión y, si un paso falla, los anteriores podrían haber quedado aplicados. El programa no cambia la configuración IPv6.

## Límites y privacidad

WinTrans no copia archivos, cuentas, contraseñas, claves de producto ni permisos, y no instala, actualiza ni modifica controladores. Las carpetas compartidas y sus permisos deben recrearse por separado. La detección puede ser incompleta: por ejemplo, podrían faltar aplicaciones de Microsoft Store, programas portables o conexiones de otro usuario.

No une equipos a dominios ni los extrae de ellos. En un equipo administrado por una empresa o perteneciente a un dominio, consulta al administrador antes de modificar la configuración.

Se han comprobado la recopilación y la lectura de un informe en el equipo de desarrollo. **Los cambios reales de IP, DNS y grupo de trabajo aún no se han probado**; valídalos primero en un equipo de pruebas con acceso físico y una copia de su configuración.

## Código fuente

El código está en `WinTrans.cs`. Para compilarlo desde PowerShell en un equipo que disponga del compilador de .NET Framework:

```powershell
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /platform:anycpu /out:WinTrans.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:System.Web.Extensions.dll WinTrans.cs
```

Consulta [LEEME.txt](LEEME.txt) para obtener las instrucciones incluidas con el programa.
