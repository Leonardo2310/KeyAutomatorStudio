# KeyAutomatorStudio 1.0.1

Editor visual de macros de teclado y mouse para Windows, desarrollado en C# con .NET 10 y WPF. La aplicación abre Dispositivos. Tanto la grabación como la ejecución requieren una acción explícita y una confirmación.

## Cambios de 1.0.1

**F15 cada minuto** usa Global con un periodo de 60 segundos. No requiere elegir una ventana. La parada de emergencia, el bloqueo de sesión y la suspensión siguen interrumpiendo la ejecución. Ninguna macro arranca automáticamente.

El esquema 3 guarda `execution.destination` y `execution.focusLoss`. La migración desde 1 y 2 asigna ventana específica y cancelación, salvo al ejemplo F15 reconocido por nombre, pista, tecla, duración y repetición. Revisa el destino antes de confirmar. Conserva una copia de los JSON antiguos si necesitas volver a 1.0.0.

La interfaz toma muestras del progreso cada 125 ms. Se revisaron las seis etapas en [tema oscuro](docs/screenshots/101-Dark.png) y [tema claro](docs/screenshots/101-Light.png) con un simulador. Las pruebas de foco y liberación usan entradas simuladas. Queda probar físicamente F15 durante varios minutos entre aplicaciones, la pausa con una tecla sostenida y la parada de emergencia con la ventana oculta.

## Instalar y abrir

1. Elige `KeyAutomatorStudio-1.0.1-win-x64.zip` para un proceso de 64 bits o `KeyAutomatorStudio-1.0.1-win-x86.zip` para uno de 32 bits. Consulta la [matriz de versiones de Windows admitidas por .NET](https://learn.microsoft.com/dotnet/core/install/windows) para tu edición y arquitectura. Las pruebas de esta versión se hicieron en un equipo con compilación de Windows 26300.
2. Comprueba la suma SHA-256 del ZIP con `Get-FileHash .\KeyAutomatorStudio-1.0.1-win-x64.zip -Algorithm SHA256` y el manifiesto de distribución `SHA256SUMS.txt`. Extrae los archivos antes de abrirlos. El manifiesto dentro del ZIP permite comprobar el ejecutable con `Get-FileHash .\KeyAutomatorStudio.exe`. Los hashes permiten detectar cambios si se dispone de una referencia fiable. Los binarios se distribuyen sin firma de editor.
3. Para usar el modo portable, crea un archivo vacío llamado `portable.flag` en la carpeta del ejecutable antes de abrirlo. Comprueba la extensión del archivo. En PowerShell puedes usar `New-Item -ItemType File -Path .\portable.flag`.
4. Abre `KeyAutomatorStudio.exe` con doble clic desde una cuenta normal. El paquete incluye el runtime y WPF. No hace falta instalar el SDK. La primera apertura puede tardar mientras .NET extrae bibliotecas nativas. Necesitas espacio y permiso de escritura en la carpeta temporal.
5. Revisa la ubicación en **Configuración**. Para empezar, abre **Mis macros**, examina una secuencia y elige una ventana de prueba sin información privada. El atajo de emergencia predeterminado es **Ctrl + Shift + F11**. Los controles de grabación son independientes.

## Bandeja y cierre

En **Configuración** puedes activar por separado ocultar al minimizar y ocultar al cerrar. Ambos ajustes vienen desactivados. La primera vez que la aplicación se oculta se muestra un aviso. Si no se puede crear el icono, la ventana permanece accesible.

| Icono | Estado |
| --- | --- |
| Teclado con reproducción azul | Inactivo |
| Reproducción verde | Ejecución o cuenta regresiva de una macro |
| Círculo rojo | Grabador en preparación, grabando o en pausa |
| Exclamación naranja | Error que puedes consultar en la ventana |

Haz doble clic en el icono para volver. El menú contextual muestra el estado y ofrece abrir, detener la operación activa o salir. Ocultar conserva la ventana nativa y el atajo registrado durante la ejecución. El indicador flotante de grabación se mantiene independiente. El modo global sigue activo al cambiar de aplicación. Los diagnósticos y las capturas puntuales requieren mantener enfocada la aplicación.

**Salir de KeyAutomatorStudio** cancela la automatización, intenta liberar las entradas, espera las escrituras y pregunta por las grabaciones o borradores sin guardar. La ventana permanece disponible si decides cancelar la salida. Si Windows bloquea una liberación, la aplicación reintenta al cerrar. La suspensión, el bloqueo, la desconexión de sesión o un cambio detectado del escritorio interrumpen la automatización. No hay reanudación automática. Un cierre forzado, un fallo de energía o un cierre de sesión impuesto por Windows pueden impedir que se complete la limpieza.

Una señal de Windows con nombre, restringida al usuario y compartida entre arquitecturas, permite una sola instancia. Abrir otra copia pide a la instancia activa que muestre su ventana. Si se encuentra en otra sesión de Windows, vuelve a esa sesión para usarla.

## Ubicación y traslado de datos

| Modo | Ruta de datos |
| --- | --- |
| Estándar | `%LOCALAPPDATA%\KeyAutomatorStudio` |
| Portable con `portable.flag` | `Data` junto a `KeyAutomatorStudio.exe` |

Cierra por completo antes de agregar o quitar el archivo de modo, actualizar o retirar la unidad. Cada ubicación mantiene sus propias preferencias y biblioteca. Para trasladar todo, copia la carpeta Data y el archivo de modo junto al nuevo ejecutable. Para compartir solo documentos usa exportación e importación. Al copiar no se conservan destinos de ejecución. Revisa coordenadas, resolución, distribución del teclado y atajos en el otro equipo.

Ante una ubicación sin escritura se indica el problema y se permite exportar a una carpeta externa accesible. La aplicación mantiene la ruta elegida. La recuperación, las copias y los registros locales requieren permisos. No uses simultáneamente la misma carpeta desde distintos equipos o usuarios.

En **Configuración → Abrir carpeta de diagnóstico** encontrarás `Diagnostics\studio.log` dentro de la ruta activa. La aplicación registra fechas UTC y códigos de inicio, cierre, interrupción y fallos. Conserva hasta dos archivos anteriores de 64 KiB cada uno y hasta 64 KiB del actual. Se excluyen mensajes de excepciones, títulos, pulsaciones, texto escrito, rutas y contenido de las macros. Si no puede escribir allí, el registro puede faltar.

[Vistas en tema oscuro](docs/screenshots/v1-DarkWide.png) · [Tema claro](docs/screenshots/v1-LightWide.png) · [Ventana estrecha oscura](docs/screenshots/v1-DarkSmall.png) · [Ventana estrecha clara](docs/screenshots/v1-LightSmall.png). La pantalla de configuración de las capturas usa una ruta de ejemplo.

## Desarrollo desde código fuente


En Windows, instala el SDK de .NET 10 y ejecuta desde la raíz del repositorio
los siguientes comandos. La primera compilación restaura los paquetes de NuGet.

```powershell
dotnet build
dotnet test
dotnet run --project src/KeyAutomatorStudio.UI
```

## Arquitectura

| Proyecto | Responsabilidad | Referencias directas |
| --- | --- | --- |
| UI | Vistas WPF y modelos de vista con CommunityToolkit.Mvvm | Core, Infrastructure |
| Core | Dominio, grabaciones, conversión, contratos de almacenamiento y motor de ejecución | Ninguna |
| Infrastructure | Adaptadores de Windows, Raw Input y persistencia JSON | Core |
| Tests | Pruebas xUnit de arquitectura, motor, adaptadores y modelos de vista | Core, Infrastructure, UI |

## Grabar y editar

![Grabador en tema oscuro](docs/screenshots/recorder.png)

**No introduzcas contraseñas, códigos de acceso ni información confidencial mientras grabas.** Los códigos de las teclas permiten reconstruir lo que escribes. Los JSON locales y sus copias se guardan en texto claro.

1. En **Grabador**, abre el selector de ventanas y elige una aplicación de prueba. La lista se carga automáticamente. Elige teclado, botones, ruedas y movimiento. Puedes elegir entre Scan Code y Virtual Key, posición absoluta o desplazamiento relativo y tres niveles de precisión.
2. Pulsa **Grabar**, confirma y activa el destino durante la cuenta de 0 a 60 segundos. Con cero segundos dispones de diez segundos para darle el foco y la captura empieza en cuanto lo recibe. El indicador flotante muestra el estado, tiempo y número de eventos. Los controles son botones, sin atajos de grabación. El atajo de emergencia pertenece a la ejecución.
3. **Pausar** excluye el tiempo de pausa. **Reanudar** vuelve a comprobar el destino. **Detener** conserva la sesión en memoria. **Cancelar** y **Descartar** la eliminan. La vista previa muestra hasta 40 eventos recientes y se actualiza cada 125 ms. El límite de 50 000 eventos pausa la captura.
4. Pulsa **Convertir en macro** y comprueba si se añadieron cierres o se ignoraron eventos incompletos. **Abrir en editor** añade el documento a la biblioteca. Revisa las pistas y aplica los cambios antes de guardar o ejecutar.

### Diseño y privacidad

- Core define `IRecordingSession<TTarget>`, `IInputRecorder`, `RecordingBuffer` y `RecordingConverter`. El reloj monotónico de `TimeProvider` descuenta las pausas. Los empates se separan por un tick para mantener el orden entre pistas.
- Infrastructure reutiliza el registro de Raw Input de `WindowsInputSession`. Solo durante el tramo activo se habilita `RIDEV_INPUTSINK` para recibir paquetes mientras la otra ventana tiene el foco. Se restaura el registro normal al pausar o terminar y se elimina al cerrar. No se instalan hooks globales. La grabación excluye la reproducción y la captura puntual. Se ignoran paquetes sin dispositivo y los marcados por la aplicación.
- Se comprueban ventana, proceso, primer plano y foco. El mouse se limita al destino y sus controles. Perder el destino o detectar un campo sensible suspende la grabación. Se rechazan títulos de autenticación conocidos al preparar la sesión y durante la revisión periódica. Se comprueba la clase del control con foco y el estilo nativo de contraseña. La detección es parcial en navegadores, controles personalizados, escritorios remotos y cambios de foco muy breves. Un indicador superior puede quedar cubierto por una aplicación en pantalla completa exclusiva. Usa ventanas normales, sin elevar permisos.
- Los eventos crudos quedan en memoria. La conversión se realiza fuera del hilo de mensajes. Se conservan los identificadores disponibles, los modificadores laterales y E0. Una entrada sostenida durante 350 ms o más se etiqueta como sostenida sin redondear su duración. `KeyRepeat` conserva cada repetición observada mientras la tecla está presionada. Los solapamientos no se fusionan en combinaciones. Las liberaciones huérfanas se cuentan y las pulsaciones abiertas se cierran al final. Suelta las entradas antes de pausar para evitar que una liberación fuera del destino prolongue una pulsación.
- Las pistas de teclado, mouse y movimiento se validan con `MacroCompiler`, que implementa `IMacroValidator`. Original conserva las muestras recibidas. Equilibrada y Compacta agrupan recorridos consecutivos en intervalos de 12 y 32 ms. Conservan extremos, cambios de sentido y arrastres cuando se capturan los botones. El movimiento absoluto usa píxeles del escritorio virtual y la posición disponible al procesar el paquete. El relativo depende del dispositivo y de la aceleración de Windows.

## Datos, recuperación e intercambio

En **Mis macros**, abre **Detalles** para editar descripción, categoría y etiquetas separadas por comas. La estrella marca favoritas. Combina búsqueda y filtros, ordena por nombre o fecha y usa **Guardar** para guardar la biblioteca completa.

| Archivo en la ruta activa | Contenido |
| --- | --- |
| `library.json` | Biblioteca válida guardada |
| `settings.json` | Tema, perfil, ANSI/ISO, sincronización, nombre de distribución manual, atajo, grabador, cuenta predeterminada, autoguardado y posición de ventana |
| `recovery.json` | Cambios aplicados pendientes cuando el autoguardado está desactivado |
| `*.json.bak` | Versión anterior al último reemplazo |

Cada cinco segundos, si la aplicación está libre y hay cambios, se actualiza la biblioteca o la copia de recuperación. Al reiniciar se ofrece recuperar la sesión pendiente. Se pueden perder los últimos cambios desde la última escritura, los borradores de acción sin aplicar y las grabaciones que aún no se hayan abierto en el editor. Un documento inválido puede impedir guardar el conjunto. Corrige el error indicado o exporta los documentos válidos individualmente. Al cerrar se guardan las preferencias. Si la distribución manual dejó de estar disponible se conserva la actual. Una posición sin monitor disponible se ignora.

`LocalPaths` implementa `IStoragePaths`. `JsonStorage` implementa `IMacroRepository` e `ISettingsRepository` mediante System.Text.Json. Valida el archivo existente y escribe un temporal en el mismo directorio, vacía los búferes a disco y lo reemplaza con respaldo. Si el original está dañado y hay una copia válida, se aparta como `*.damaged-<id>` y se avisa de la recuperación. Si no se puede recuperar o la versión es futura, conserva los archivos y revisa el error antes de restaurar una copia manualmente.

El esquema actual usa `{"schemaVersion":3,"data":[]}` para una biblioteca vacía. Cada elemento contiene `id` (GUID), `description`, `category`, `tags`, `favorite`, `created`, `modified`, `definition` y `execution`. La definición incluye nombre, pistas y acciones con tipo, inicio, duración, descriptores y desplazamientos. Los tipos son nombres de enumeración y las fechas incluyen zona horaria. Los valores TimeSpan conservan hasta siete cifras decimales de segundo. `cyclePeriod` mide la distancia entre inicios y excluye una espera adicional. `cycles` nulo significa repetición indefinida. Para las preferencias, `data` es un objeto. El lector migra en memoria la versión 1 añadiendo `favorite` con valor falso si faltaba. Nuevas versiones requieren una migración explícita antes de validar.

**Exportar biblioteca** y el botón de exportación individual usan el mismo esquema fuera de la carpeta interna. **Importar** permite seleccionar varios archivos. Elige reemplazar, copiar con un nuevo GUID u omitir cada colisión. Los identificadores repetidos dentro de un mismo archivo se rechazan. La importación procesa datos, limpia el destino de ejecución y nunca inicia una macro. No se guardan ventanas de destino, identificadores de dispositivo, handles, controles ni historiales. Revisa la macro y vuelve a elegir el destino antes de ejecutarla. La aplicación no envía estos datos a servicios externos.

Límites de lectura y escritura locales y de intercambio — 16 MiB, profundidad JSON de 24, hasta 500 macros y 50 000 acciones por biblioteca, 100 pistas por macro y 32 entradas por acción. La importación admite hasta 100 archivos con 16 MiB en conjunto.

[Grabador en ventana estrecha](docs/screenshots/recorder-small.png) · [Configuración](docs/screenshots/settings.png) · [Importar](docs/screenshots/import.png) · [Exportar](docs/screenshots/export.png)

## Biblioteca local y editor

Los ejemplos se crean al inicializar una biblioteca nueva. Una biblioteca vacía guardada permanece vacía. En Mis macros puedes crear, abrir, duplicar y eliminar documentos. Para renombrar, escribe en el título y sal del campo. Los cinco ejemplos iniciales son HOLA + Enter, F15 cada minuto, H sostenida cinco segundos, Ctrl + Shift + S y teclado con mouse simultáneos. Ninguno se inicia solo.

![Línea de tiempo con dos pistas](docs/screenshots/timeline.png)

[Mis macros](docs/screenshots/library.png) · [Secuencia](docs/screenshots/sequence.png) · [Propiedades](docs/screenshots/properties.png) · [Selector visual](docs/screenshots/picker.png) · [Ventana estrecha](docs/screenshots/narrow.png)

### Editar una acción

1. Abre una macro, elige una pista y pulsa **＋ Acción**. Las nuevas acciones proponen como inicio el final de la macro. Para modificar una acción existente, selecciónala en la lista o en la línea de tiempo.
2. En **Elegir entrada**, selecciona una tecla, un botón, un eje de rueda o una entrada adicional. También puedes capturar una pulsación física usando el filtro elegido en Dispositivos. Vuelve al inspector para ajustar la identificación y usa **Usar selección**. En KeyCombination repite este paso para cada tecla. **Limpiar** vacía la combinación en edición.
3. Elige Scan Code para una posición física o Virtual Key para un código lógico. El cambio de identificación se aplica al incorporar la selección. Las acciones guardadas conservan su descriptor original al cambiar la distribución. Las coordenadas X e Y de MouseMove son relativas salvo que se active el modo absoluto. Para MouseScroll se usan desplazamientos de rueda con signo.
4. Define el tiempo en ms, s, min u h. **Aplicar** incorpora el borrador al documento. **Insertar antes** usa el inicio de la acción seleccionada y desplaza las acciones que comienzan allí o después por la duración insertada. Al modificar una acción, **Desplazar acciones posteriores** conserva la separación de las acciones posteriores a su final anterior. Si no se activa, las demás conservan sus tiempos absolutos.
5. La compilación valida el documento después de cada cambio y antes de iniciar. Los borradores modificados bloquean la ejecución hasta aplicar o volver a seleccionar. Cambiar la selección descarta el borrador. Duplicar una pista conserva los tiempos y puede producir conflictos que hay que resolver.

**Secuencia** ordena las acciones por inicio y señala solapamientos sin aplanarlos. **Línea de tiempo** representa las mismas acciones en carriles por pista. Arrastra un bloque para cambiar el inicio y su borde derecho para cambiar la duración cuando proceda. El ajuste opcional es de 100 ms. Los eventos breves tienen un ancho mínimo para poder seleccionarlos. Para intervalos largos usa el zoom o escribe el tiempo exacto. El inspector pasa debajo del área central en ventanas estrechas.

Marca varias acciones con los interruptores o Ctrl + clic. Con el foco en el editor, fuera de los campos de texto, usa Ctrl + N para preparar una acción, Ctrl + A para alternar todas las marcas, Ctrl + C/V para copiar y pegar, Ctrl + D para duplicar, Supr para borrar y Ctrl + Z/Y para deshacer o rehacer cambios del documento. Pegar añade el grupo al final, conservando los intervalos relativos y las pistas disponibles. El portapapeles y el historial son internos a cada documento.

### Semántica de los tiempos

| Control | Referencia |
| --- | --- |
| Inicio absoluto | Tiempo desde el comienzo del ciclo |
| Intervalo entre inicios | Inicio anterior más el intervalo |
| Espera tras la anterior | Final anterior más la espera |
| Duración | Tiempo desde Down hasta Up, o extensión de Delay |
| Espera al terminar | Duración de ciclo más la espera adicional |
| Periodo entre inicios | Tiempo total entre comienzos de ciclo |

MacroEditorViewModel mantiene una MacroDefinition por documento. Las filas y bloques son proyecciones de sus acciones. El historial conserva versiones anteriores. MacroExecutionOptions mantiene su constructor y añade la propiedad opcional CyclePeriod. El motor calcula una sola vez la espera como periodo menos duración compilada. Se rechaza un periodo inferior a la duración o combinado con BetweenCycles distinto de cero. El reloj monotónico sigue anclado al inicio.

Por ejemplo, F15 durante 50 ms con periodo de 60 s deja una espera de 59,95 s y empieza en 0, 60, 120 y 180 s. Con una espera posterior de 60 s, el segundo inicio sería 60,05 s. HOLA + Enter usa 0, 1, 3, 7 y 9 s desde el inicio del ciclo.

### Seleccionar una ventana

El editor en modo **Ventana específica** y el grabador cargan sus listas automáticamente. Cada uno conserva su propia selección. Abre el selector y filtra por título o nombre de aplicación. Si el título está cortado, coloca el puntero sobre la fila para leerlo completo. Puedes seleccionar una aplicación minimizada y restaurarla durante la cuenta regresiva. **Global** oculta el selector.

El selector vuelve a consultar las ventanas al abrirse y cuando KeyAutomatorStudio recupera el foco. El botón de flecha circular permite actualizar a petición. Windows puede omitir avisos de apertura y cierre. Cuando llegan, se agrupan durante 220 ms. La búsqueda filtra en memoria y no enumera ventanas en cada pulsación.

`WindowsInputSession` recibe avisos del shell. `AutomationTarget` descarta ventanas propias, ocultas, auxiliares, deshabilitadas o sin identidad verificable. La lista se prepara en segundo plano. Se muestra el nombre del ejecutable sin extensión y un símbolo de reserva si falta el icono. Un cambio de título conserva la selección. Al iniciar se vuelven a comprobar la ventana, el hilo, el proceso y su hora de creación. Si el destino desaparece, hay que seleccionar otro y volver a confirmar.

Se verificó la apertura, minimización y cierre de una ventana WPF de prueba en otro proceso, sin enviar entradas. Las pruebas automatizadas de sustitución de procesos, filtrado y confirmación usan ventanas simuladas. Las vistas del selector en [tema oscuro](docs/screenshots/Picker-Dark.png) y [tema claro](docs/screenshots/Picker-Light.png) usan datos de ejemplo.

### Ejecutar sobre otra ventana

1. Usa una aplicación de prueba sin datos sensibles. Selecciona una ejecución única, finita o indefinida. La cuenta regresiva inicial predeterminada es de cinco segundos.
2. Elige **Ventana específica** para texto, combinaciones sensibles y mouse. Busca y selecciona la ventana. Elige cancelar o pausar al perder el foco. Para **Global**, cada entrada se envía a la aplicación activa, incluso si cambias de ventana o vuelves al editor. El puntero determina dónde se realizan los clics. Diagnóstico sigue limitado a su zona de prueba.
3. Pulsa **Ejecutar** para revisar el resumen integrado. Solo **Iniciar** autoriza el envío. Activa el destino durante la cuenta regresiva. La barra inferior muestra el ciclo, el tiempo total incluida la pausa y el tiempo restante. Puedes navegar y editar otras macros. La definición activa queda bloqueada.
4. Tras la cuenta se verifica el foco antes de cada evento y a intervalos de hasta 50 ms durante las esperas de ventana específica. La pausa congela el reloj de la secuencia. Se sueltan las entradas sostenidas sin volver a pulsarlas y se omiten sus repeticiones y liberaciones pendientes. Al recuperar el foco se conserva el tiempo restante sin acumular eventos atrasados. Si desaparece la ventana o se intenta hacer clic o girar la rueda fuera del destino, se cancela. Windows no garantiza que el foco permanezca estable entre la comprobación y el envío.
5. Usa **Detener** o el atajo configurado para cancelar. SendInput no garantiza una entrega atómica a una ventana y no distingue controles dentro de ella. Para pruebas limitadas a la superficie local utiliza Diagnóstico.

## Definir y ejecutar una macro

El llamador proporciona un `IInputSimulator` y solicita explícitamente la ejecución.
Este ejemplo recibe el simulador y el token como parámetros.

```csharp
using KeyAutomatorStudio.Core;

static Task<MacroExecutionResult> RunAsync(IInputSimulator simulator, CancellationToken token)
{
    InputDescriptor key = new(InputKind.VirtualKey, 'H');
    MacroDefinition macro = new("Ejemplo", [
        new("Teclado", [new(MacroActionKind.KeyPress, TimeSpan.Zero,
            TimeSpan.FromMilliseconds(60), [key])])
    ]);
    return new MacroExecutionEngine(simulator).ExecuteAsync(macro,
        new(Cycles: 3, BetweenCycles: TimeSpan.FromMilliseconds(100)),
        cancellationToken: token);
}
```

### Línea de tiempo y validación

- Cada `MacroAction.Start` se mide desde el inicio del ciclo. Las pistas comparten
  el mismo origen. La duración del ciclo es el máximo de inicio más duración.
  `Delay` reserva tiempo sin emitir eventos ni desplazar otras acciones.
- `KeyPress`, `MouseClick` y `KeyCombination` admiten duración cero. Las combinaciones
  presionan las teclas en el orden indicado y las sueltan en orden inverso.
  `KeyHold` y `MouseHold` requieren duración positiva. Down y Up son instantáneos.
  `MouseMove` y `MouseScroll` emiten un desplazamiento relativo instantáneo en X e Y.
- `MacroCompiler` implementa `IMacroValidator` e `IMacroCompiler` para que ambos
  recorridos apliquen las mismas reglas. Ordena por tiempo, primero las liberaciones
  de pulsaciones anteriores y después los demás eventos en orden de pista y acción.
  Una pulsación instantánea conserva juntos sus eventos. La simultaneidad se
  representa mediante intervalos superpuestos y envíos ordenados.
- La identidad incluye tipo de código, valor y marca de tecla extendida.
  El modificador describe la tecla. Para una combinación se incluye cada tecla
  explícitamente. Corresponder códigos virtuales con scan codes requiere conocer
  la distribución del teclado y queda a cargo de WindowsInputMapper.
- Se rechazan pulsaciones superpuestas sobre la misma entrada, liberaciones sin
  pulsación y liberaciones explícitas que interrumpan acciones temporizadas.

### Ejecución

- `Cycles` vale 1 por defecto. El valor `null` repite hasta cancelar y requiere
  una duración de ciclo o espera positiva. `Countdown` se aplica una sola vez.
  `BetweenCycles` solo se aplica entre ciclos.
- `MacroClock` usa marcas monotónicas de `TimeProvider`. Los plazos se calculan
  desde el inicio de la ejecución, incluidos los ciclos. Los eventos atrasados
  se envían en orden sin otra espera. La precisión depende del sistema.
- Solo se permite una ejecución por instancia de simulador, incluso si varios
  motores la comparten. Una ejecución concurrente lanza `InvalidOperationException`.
  Los errores de validación lanzan `ArgumentException` antes de enviar entradas.
- `IProgress<MacroProgress>` informa el estado, ciclo y eventos enviados del plan.
  El resultado indica ciclos completos, estado terminal y errores de ejecución.
  Al terminar cada ciclo, cancelar o fallar, el motor intenta soltar en orden
  inverso todas las entradas pendientes con un token sin cancelar. Si falla una
  liberación, intenta las demás y devuelve `Failed` con los errores.

## Integración con Windows

El ejemplo anterior sirve para simuladores del motor. Para usar Windows, la
ventana mantiene una única `WindowsInputSession` y proporciona `IWindowMessages`.
El hilo de WPF atiende los mensajes y conserva la afinidad de registro de atajos.
El motor trabaja en otro hilo. Todas las operaciones de sesión se inician en
el hilo de la ventana. Al cerrarla se espera la cancelación y la limpieza.

### Ejecución y parada

- Solo un comando explícito del usuario debe invocar `RunAsync`. Se registra
  Ctrl + Shift + F11 con `MOD_NOREPEAT` antes del primer envío y se libera al
  terminar. [Microsoft reserva F12 para el depurador](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerhotkey).
  Si el registro falla, se propaga `Win32Exception` y no se envía nada.
  En Configuración se puede elegir otro `EmergencyHotkey` elegido por el usuario.
  También se puede cancelar mediante `Cancel()` o un `CancellationToken`.
- [SendInput](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-sendinput)
  actúa sobre el destino que tiene el foco. El foco puede cambiar y el estado
  previo de teclas físicas puede interferir. Windows puede bloquear el envío
  por nivel de integridad. El código de error y el conteo por sí solos no
  identifican UIPI. No se solicita elevación.
- Cada Down o Up viaja en una llamada individual. El adaptador conserva la
  liberación exacta solo tras un Down aceptado. Una rueda de dos ejes agrupa
  vertical y horizontal. Ante envío parcial se informa cantidad solicitada,
  insertada y último error sin repetir el desplazamiento aceptado.
  Si persiste un fallo de liberación, la sesión bloquea otras operaciones y
  reintenta al cerrar. Windows puede seguir rechazando la operación.
- Los tamaños en bytes de INPUT, KEYBDINPUT y MOUSEINPUT son 40, 24 y 32
  en x64 y 28, 16 y 24 en x86. Se usa una unión explícita y `nuint` para
  ULONG_PTR, con alineación natural según la
  [declaración de INPUT](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-input).

### Teclado, distribución y mouse

- `WindowsKeyboardLayoutService` consulta el HKL del hilo actual mediante
  GetKeyboardLayout. En la ventana, `Changed` refleja WM_INPUTLANGCHANGE.
  Las etiquetas usan GetKeyNameTextW y dependen de Windows, incluida la
  distribución activa (español latinoamericano, español de España, inglés
  de EE. UU. u otra instalada). El HKL de otra aplicación podría diferir.
- WindowsCompiler comprueba conflictos tanto en los descriptores originales
  como en sus equivalencias según MapVirtualKeyExW al iniciar la ejecución.
  Down y Up explícitos deben usar la misma identidad. Un VK sin correspondencia
  conocida conserva su identidad. Para izquierda y derecha usa VK específicos
  (A0 a A5 en hexadecimal) o scan codes con la marca E0 separada.
- Pause usa VK_PAUSE porque E1 no se representa como E0. Print Screen usa
  VK_SNAPSHOT extendido. El comportamiento de estas teclas depende del sistema.
  Alt Gr se identifica por Alt derecho y la distribución puede generar además
  Ctrl. La captura individual no reconstruye secuencias compuestas. En el
  teclado numérico se distingue E0 de la navegación y del Enter principal.
  Num Lock puede cambiar la interpretación de un VK.
- Los botones 1 a 5 son izquierdo, derecho, central, X1 y X2. DeltaX y DeltaY
  de rueda son unidades Win32 con signo (120 por paso convencional).
  El movimiento relativo puede verse afectado por la aceleración del sistema.
  En MouseMove con `Absolute = true` los dos valores son píxeles físicos del
  escritorio virtual, incluido (0, 0). Esta propiedad opcional preserva los
  constructores de Core. Se admiten orígenes negativos y se normaliza cada eje
  de 0 a 65535. Se rechazan puntos fuera del rectángulo. Los huecos entre
  monitores pueden no ser accesibles.
- WindowsDisplayService expone límites, DPI disponibles y cursor físico.
  Las consultas de geometría usan temporalmente Per Monitor V2 (Windows 10
  1703 o posterior). GetDpiForMonitor depende de la conciencia DPI del
  proceso. Convierte unidades lógicas de WPF a píxeles antes de usar el motor.

### Dispositivos y captura puntual

La sesión registra teclado y mouse de primer plano con RIDEV_DEVNOTIFY.
[Raw Input permite un destino por clase y proceso](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registerrawinputdevices).
La colección `Devices.Enumerate()` incluye también otros HID. Las notificaciones
de llegada y retirada cubren las clases registradas. Los identificadores son
temporales. El número declarado de teclas o botones no describe el formato
físico exacto ni garantiza acceso a botones propietarios.

`CaptureNextAsync` espera una sola entrada por tiempo limitado. Admite filtros
por dispositivo y estado (pulsación por defecto, liberación o ambos).
Solo lee WM_INPUT durante esa espera. Ignora paquetes sin dispositivo,
movimiento, rueda y la marca de inyección propia. Captura y ejecución son
mutuamente excluyentes. Se detiene al recibir la entrada, cancelar, cerrar o
agotar el plazo. La última selección permanece en memoria y se descarta al cerrar. Esta captura puntual requiere que la aplicación esté en primer plano.


## Dispositivos y sincronización

![Mapa portátil con selección de H](docs/screenshots/devices.png)

- **Formato físico** selecciona portátil, completo, TKL, 75 %, 65 %, 60 % o bloque numérico. ANSI e ISO cambian las posiciones de Enter, Shift y las teclas vecinas. El perfil es manual. Las posiciones y dimensiones se expresan en unidades de tecla. Al reducir el espacio, el mouse pasa debajo del teclado y el mapa permite desplazamiento horizontal si alcanza su tamaño mínimo.
- **Sincronizar con Windows** está activado inicialmente. WindowsKeyboardLayoutService obtiene el HKL del hilo de la ventana al iniciar, al recuperar el foco y después de WM_INPUTLANGCHANGE. La selección de formato se conserva. Desactiva el interruptor para previsualizar otra distribución cargada en Windows. Esto no activa otro idioma ni modifica las macros.
- GetKeyboardLayoutList proporciona los HKL disponibles. El nombre se consulta en el catálogo local de Windows cuando se puede resolver el identificador. El HKL distingue variantes. MapVirtualKeyExW y [ToUnicodeEx](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-tounicodeex) generan las leyendas base, Shift y Alt Gr. Se usa la bandera 4 para preservar el estado de teclas muertas. Los detalles aparecen al pasar el puntero. Las etiquetas representan una pulsación aislada, sin reconstruir composiciones de un IME ni capas Fn del fabricante.
- En ejecución se conserva la distribución inicial del simulador y la liberación nativa preparada para cada pulsación. Una actualización visual no cambia los identificadores VirtualKey o ScanCode. El texto que interprete una aplicación puede variar si Windows cambia de idioma.
- Haz clic en una tecla o región del mouse para inspeccionarla. Multimedia abre el bloque superior. F13 a F24 y las entradas ausentes en el perfil están en el catálogo plegable. Para identificar un botón propietario que emita teclas usa **Capturar tecla**.
- Elige el filtro de dispositivo y pulsa **Capturar tecla** o **Capturar botón**. Hay diez segundos para pulsar la entrada. Puedes detener la espera o salir de la ventana. La selección muestra los códigos disponibles y el identificador del dispositivo incluso si la entrada no tiene representación gráfica.
- Abre **Dispositivos detectados y pantallas** para revisar los datos declarados y la ubicación de los monitores. La aplicación usa PerMonitorV2. **Configuración** permite alternar el tema y cambiar la combinación de emergencia.

Otras vistas de la aplicación — [portátil ISO en ventana estrecha](docs/screenshots/small.png), [completo latinoamericano](docs/screenshots/full.png), [75 % internacional](docs/screenshots/compact.png) y [diagnóstico](docs/screenshots/diagnostic.png).

## Diagnóstico y comprobación manual

1. Abre **Diagnóstico**. Haz clic en la zona de prueba para visualizar pulsaciones, liberaciones, rueda y posición del cursor. La lista mantiene hasta 100 eventos de la zona en memoria. No es un grabador global.
2. Selecciona una prueba y pulsa **Iniciar prueba**. La confirmación informa del atajo activo. Si lo aceptas y Windows registra el atajo, comienza una cuenta regresiva de tres segundos. Mantén la ventana y la zona enfocadas. Evita tocar el mouse durante las pruebas de movimiento y clics.
3. Pulsa **Detener** o **Ctrl + Shift + F11** para interrumpir la ejecución. Cambiar de ventana o perder el foco de la zona también cancela. Si el atajo está ocupado, elige otro en Configuración. La navegación y los ajustes críticos se bloquean mientras la operación esté activa.
4. Antes de cada nueva pulsación o movimiento se comprueba el foco y la ventana en primer plano. Los clics requieren que el cursor esté en el interior de la zona y sobre la ventana prevista. Las liberaciones permanecen habilitadas durante la cancelación. SendInput no permite fijar atómicamente un destinatario. La aceleración de Windows puede alterar la distancia del movimiento relativo.
5. Comprueba el resultado y los tiempos en la lista. Prueba los distintos perfiles con la sincronización activada y desactivada. Repite la comprobación tras cambiar de ventana, cambiar de distribución y conectar o desconectar un dispositivo.

| Prueba | Secuencia |
| --- | --- |
| HOLA + Enter | H, O, L, A y Enter a los 0, 1, 3, 7 y 9 segundos |
| F15 periódico | Una pulsación cada 60 segundos hasta detener |
| Tecla sostenida | H durante cinco segundos |
| Combinación | Shift izquierdo y H |
| Mouse | Centrado y clics izquierdo, derecho, central, X1 y X2 |
| Movimiento | Centro absoluto, desplazamiento relativo y regreso al centro |
| Simultánea | H sostenida y clic izquierdo |
| Cancelación | H durante un máximo de diez segundos con cancelación solicitada dos segundos después de la cuenta regresiva |

## Pruebas automatizadas y alcance

Ejecuta también `dotnet test -c Release --arch x64` y `dotnet test -c Release --arch x86` con ambos runtimes de escritorio instalados. Las pruebas referencian UI para verificar los modelos de vista y se dirigen a net10.0-windows. Las consultas nativas de solo lectura verifican las distribuciones disponibles, monitores y dispositivos. Las entregas de entradas, la pérdida de foco, los conflictos de atajo y los paquetes de captura usan simuladores. Ninguna prueba automatizada envía eventos reales.

Las pruebas de grabación usan paquetes simulados y reloj controlable. Las de persistencia usan directorios temporales. Para compilar y probar ambas arquitecturas desde la raíz en Windows, ejecuta

```powershell
dotnet build -c Release --no-incremental -p:PlatformTarget=x64
dotnet test -c Release --arch x64
dotnet build -c Release --no-incremental -p:PlatformTarget=x86
dotnet test -c Release --arch x86
dotnet build -c Release --no-incremental
```

La última compilación vuelve a generar las salidas predeterminadas para evitar reutilizar ensamblados x86 al iniciar la aplicación desde un proceso de 64 bits.

### Comprobación física del grabador

1. Con permisos normales, abre un documento vacío de prueba y activa el grabador únicamente para esa ventana. Confirma que el indicador esté visible y que la cuenta no registre acciones.
2. Escribe HOLA y Enter, mantén H y prueba ambos Shift por separado. Prueba botones, ruedas y un arrastre dentro de una zona inocua. Repite con movimientos relativos y absolutos.
3. Pausa, espera y reanuda. Cambia de ventana y verifica que la captura se suspenda. Comprueba el bloqueo con un control nativo de contraseña vacío, sin escribir ningún dato. Cancela y comprueba que se borre la vista previa.
4. Repite con datos ficticios, detén y convierte. Compara tiempos, repeticiones, extremos del recorrido y superposiciones en el editor. Guarda y vuelve a abrir. Comprueba que no se inicien acciones, que los ejemplos no se dupliquen y que debas volver a seleccionar el destino.
5. Exporta una copia y vuelve a importarla. Prueba las tres respuestas a duplicados con documentos desechables. Verifica la posición restaurada al desconectar un monitor.

## Publicar desde el repositorio

Ejecuta desde la raíz con Windows PowerShell y el SDK .NET 10. El script genera los paquetes completos. Puedes usar los perfiles por separado para obtener solo el binario publicado.

```powershell
.\scripts\Publish.ps1
dotnet publish src/KeyAutomatorStudio.UI -c Release -p:PublishProfile=win-x64
dotnet publish src/KeyAutomatorStudio.UI -c Release -p:PublishProfile=win-x86
```

Los perfiles Release producen ejecutables autocontenidos comprimidos de archivo único. Se desactivaron trimming y Native AOT para conservar los recursos, la reflexión y el enlace de datos de WPF. `IncludeNativeLibrariesForSelfExtract` incluye componentes nativos que el host [extrae bajo la carpeta temporal de Windows](https://learn.microsoft.com/dotnet/core/deploying/single-file/overview), normalmente en `%TEMP%\.net`. El modo portable cambia la ubicación de los datos de usuario. El runtime sigue usando su caché de extracción.

Los archivos de distribución quedan en `artifacts/1.0.1`, excluido de Git. Cada ZIP incluye el EXE, la guía INICIO.txt, este README, las capturas, la suma del ejecutable y los avisos de .NET, Windows Desktop y CommunityToolkit.Mvvm. El script genera `artifacts\1.0.1\SHA256SUMS.txt` con las sumas de ambos ZIP y ejecutables. El empaquetado selecciona solo los archivos de distribución. No incluye carpetas Data, registros ni preferencias. Los iconos son originales y se regeneran con `scripts\New-Icons.ps1`.

## Validación para la entrega

- **Automatizada.** La suite xUnit incluye casos de permisos, rutas Unicode, recuperación en solo lectura, exclusión entre instancias, rotación de registros, estados de bandeja y cierre durante captura, grabación y ejecución. Los ensayos de entrada usan simuladores.
- **Nativa en el equipo de desarrollo.** Se iniciaron los ejecutables extraídos, se comprobaron los dos modos, la creación de archivos, el registro del icono, la restauración al invocar una segunda instancia y el cierre. Se revisaron las seis secciones en ambos temas y a dos tamaños. Estas comprobaciones se realizaron sin enviar teclas ni capturar pulsaciones físicas.
- **Manual pendiente.** Usa la lista siguiente con datos ficticios y una aplicación de prueba en cada equipo de destino.

### Lista de comprobación física y en otros equipos

- [ ] Probar el ZIP de la arquitectura adecuada en un equipo compatible sin SDK ni runtime compartido de .NET 10, con cuenta estándar y una carpeta con espacios y acentos.
- [ ] Comprobar el aviso al ocultar, los cuatro iconos, el doble clic y el menú de la bandeja. Repetir con distintas escalas DPI y tras reiniciar el Explorador.
- [ ] Capturar teclas físicas, modificadores de ambos lados, teclas extendidas y botones adicionales. Cambiar la distribución y confirmar las etiquetas.
- [ ] Seguir el procedimiento de grabación anterior, revisar la línea de tiempo y reproducir una vez en una ventana desechable. Comprobar rueda horizontal y vertical, clics, arrastres y movimientos relativos y absolutos.
- [ ] Detener desde la bandeja y con el atajo de emergencia durante una pulsación sostenida. Verificar la liberación de teclas y botones y repetir con la ventana principal oculta.
- [ ] Probar bloqueo, suspensión, cambio de escritorio y pérdida de foco en una operación inocua. Verificar que no se reanude automáticamente.
- [ ] Mover una biblioteca portable a otro equipo y comprobar las opciones y la selección manual de destino. Probar recuperación y cierre durante el guardado con copias de prueba.

