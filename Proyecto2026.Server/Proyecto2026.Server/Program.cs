using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Proyecto2026.BD.Datos;
using Proyecto2026.BD.Datos.Entity;
using Proyecto2026.Repositorio.Repositorios;
using Proyecto2026.Server.Client.Pages;
using Proyecto2026.Server.Components;
using Proyecto2026.Server.Seguridad;
using Proyecto2026.Servicios.ServicioHTTP;

if (args.Length == 2 && args[0] == "hash")
{
    Console.WriteLine(PasswordHelper.Hash(args[1]));
    return;
}

var builder = WebApplication.CreateBuilder(args); // Crear un generador de aplicaciones web
                                                  // con los argumentos de línea de comandos

var connectionString = builder.Configuration.GetConnectionString("ConnSqlServer");
// Obtener la cadena de conexión desde el archivo appsettings.json

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
// Agregar el contexto de la base de datos y configurar la cadena de conexión para SQL Server

var keysPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("ANInstalaciones");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.Cookie.Name = "AN.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = async ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                ctx.Response.ContentType = "text/plain";
                await ctx.Response.WriteAsync("No autorizado");
                return;
            }
            ctx.Response.Redirect(ctx.RedirectUri);
        };
    });

builder.Services.AddAuthorization(options => options.FallbackPolicy = options.DefaultPolicy);

builder.Services.AddRazorComponents() // agregar servicios para componentes Razor
    .AddInteractiveServerComponents() // agregar servicios para componentes interactivos del lado del servidor
    .AddInteractiveWebAssemblyComponents(); // agregar servicios para componentes interactivos del lado del cliente

#region Servicios
builder.Services.AddSwaggerGen();
builder.Services.AddControllersWithViews(); // Agregar servicios para controladores y vistas
builder.Services.AddRazorPages(); // Agregar servicios para páginas Razor

builder.Services.AddScoped(sp =>
{
    var navigationManager = sp.GetRequiredService<NavigationManager>();
    return new HttpClient { BaseAddress = new Uri(navigationManager.BaseUri) };
}); // Agregar un servicio HttpClient con la dirección base de la aplicación web
#endregion

#region Inyeccion de dependencias
builder.Services.AddScoped<IHttpService, HttpService>();
builder.Services.AddScoped<IPagoEmpleadoRepositorio, PagoEmpleadoRepositorio>();
builder.Services.AddScoped<PagoEmpleadoRepositorio>();
builder.Services.AddScoped<IPagoRepositorio1, PagoRepositorio>();
builder.Services.AddScoped<ITrabajoRepositorio, TrabajoRepositorio>();
builder.Services.AddScoped<IReservaRepositorio, ReservaRepositorio>();
builder.Services.AddScoped<IClienteRepositorio, ClienteRepositorio>();
builder.Services.AddScoped<IEmpleadoRepositorio, EmpleadoRepositorio>();
builder.Services.AddScoped<IMaterialRepositorio, MaterialRepositorio>();
#endregion

var app = builder.Build(); // Crear la aplicación web

if (app.Environment.IsDevelopment()) // Si el entorno es de desarrollo, habilitar la depuración de WebAssembly
{
    app.UseWebAssemblyDebugging();
    app.UseSwagger();
    app.UseSwaggerUI();
}
else // Si el entorno no es de desarrollo, habilitar el manejo de excepciones y HSTS
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts(); // Habilitar HSTS (HTTP Strict Transport Security) para mejorar la seguridad de la aplicación
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery(); // Habilitar la protección contra ataques CSRF (Cross-Site Request Forgery) en los formularios de Blazor

app.MapStaticAssets().AllowAnonymous(); // Debe ir ANTES de MapRazorComponents: sirve los archivos estáticos y los de _framework

app.MapControllers(); // Mapear los controladores a las rutas correspondientes
app.MapRazorPages();

app.MapGet("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Redirect("/login"); });

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Proyecto2026.Server.Client._Imports).Assembly);
// esto es para mapear los componentes de Razor y Blazor, y habilitar el modo de renderizado
// interactivo del lado del servidor y del lado del cliente
// además de agregar ensamblados adicionales para que se puedan usar en los componentes

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();

    if (!db.Admins.Any())
    {
        db.Admins.Add(new Admin
        {
            NombreUsuario = "antonio",
            PasswordHash = "100000.zi3a7UY0Wto8wG7LR7gz4g==.1uNoHWaiJW8bkTcZztemqypzqWIg4TlJvoko4J1S4Og=",
            Activo = true
        });
        db.SaveChanges();
    }
}

app.Run();
// Iniciar la aplicación web y escuchar las solicitudes entrantes