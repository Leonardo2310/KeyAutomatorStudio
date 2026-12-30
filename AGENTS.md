# Guía de trabajo

- Usa C# y .NET 10. Mantén habilitados los tipos de referencia anulables y los usings implícitos.
- Mantén Core independiente de otros proyectos, WPF y las API de Windows.
- Implementa los adaptadores de Windows y la persistencia en Infrastructure, que solo referencia Core.
- Usa WPF y CommunityToolkit.Mvvm en UI. Coloca el estado y los comandos en los modelos de vista y reserva el código asociado a las vistas para tareas de presentación.
- Agrega pruebas xUnit en tests/KeyAutomatorStudio.Tests. Las pruebas de arquitectura leen los archivos de proyecto del repositorio.
- Ejecuta `dotnet build` y `dotnet test` desde la raíz en Windows antes de entregar cambios.
