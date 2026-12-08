using System.Net;
using Compze.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Compze.DbPool.Service._private.WebPages;

///<summary>The service's web pages: what the service is doing, the <see cref="Status.StatusReport"/> its <c>status</c> command prints, served<br/>
/// read-only over HTTP by the service's own process, at <see cref="DbPoolServiceConfiguration.WebPagePort"/>. A browser on any machine that<br/>
/// reaches the service opens them at <see cref="Address"/>, the <see cref="OverviewPage"/>, and moves between them by the link bar on top of<br/>
/// each, which <see cref="PageFrame"/> shows.</summary>
///<remarks>ASP.NET Core's Kestrel serves them, and renders each on the server for each request: plain HTML, which asks the browser to load it<br/>
/// again every two seconds. No script, and no connection held open between loads.</remarks>
sealed class DbPoolServiceWebPages : IAsyncDisposable
{
   readonly WebApplication _application;

   DbPoolServiceWebPages(WebApplication application, Uri address)
   {
      _application = application;
      Address = address;
   }

   ///<summary>Where a browser opens the pages, at their <see cref="OverviewPage"/>: at the address the pools reach the service at, and the<br/>
   /// pages' port.</summary>
   internal Uri Address { get; }

   ///<summary>Starts serving the pages of <paramref name="service"/> at <paramref name="listenAt"/>: <paramref name="reachedAt"/> is the address<br/>
   /// of this machine that other machines reach them at, as they do the service.</summary>
   internal static async Task<DbPoolServiceWebPages> StartAsync(DbPoolService service, IPEndPoint listenAt, IPAddress reachedAt)
   {
      var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
      builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel => kestrel.Listen(listenAt));
      builder.Services.AddRoutingCore();
      builder.Services.AddRazorComponents();
      builder.Services.AddSingleton(service);
      builder.Services.AddSingleton<IHostLifetime, StartedAndStoppedByTheService>();
      builder.Services.AddSingleton<ILoggerProvider, ServiceLogOfTheWebPages>();
#pragma warning disable CA2000 // Disposed below when the start fails, and by the pages it is handed to otherwise.
      var application = builder.Build();
#pragma warning restore CA2000
      try
      {
         application.UseAntiforgery();
         application.MapRazorComponents<PageFrame>();
         await application.StartAsync().caf();
         return new DbPoolServiceWebPages(application, new Uri($"http://{new IPEndPoint(reachedAt, PortOf(application))}{OverviewPage.Address}"));
      }
      catch
      {
         await application.DisposeAsync().caf();
         throw;
      }
   }

   ///<summary>The port <paramref name="application"/> listens at: the one configured, or the one the operating system picked for port 0.</summary>
   static int PortOf(WebApplication application) =>
      new Uri(application.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single()).Port;

   ///<summary>Stops serving the pages: the requests under way are answered first.</summary>
   public async ValueTask DisposeAsync()
   {
      await _application.StopAsync().caf();
      await _application.DisposeAsync().caf();
   }

   ///<summary>The lifetime of the pages' host: the <see cref="DbPoolService"/> they show starts and stops it, as the service itself starts and<br/>
   /// stops. The default, a console's lifetime, would stop it on Ctrl+C, or as Windows shuts down, apart from the service.</summary>
   sealed class StartedAndStoppedByTheService : IHostLifetime
   {
      public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
      public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
   }
}
