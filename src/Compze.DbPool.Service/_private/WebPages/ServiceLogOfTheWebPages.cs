using Microsoft.Extensions.Logging;

namespace Compze.DbPool.Service._private.WebPages;

///<summary>Where ASP.NET Core logs what goes wrong serving the <see cref="DbPoolServiceWebPages"/>, such as a request whose page failed to<br/>
/// render: the warnings and errors go to the <see cref="ServiceLog"/>, and the rest nowhere.</summary>
sealed class ServiceLogOfTheWebPages : ILoggerProvider, ILogger
{
   public ILogger CreateLogger(string categoryName) => this;

   public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

   public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

   public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
   {
      if(!IsEnabled(logLevel)) return;
      var message = $"The web pages: {formatter(state, exception)}";
      if(exception is null) ServiceLog.Warning(message);
      else if(logLevel >= LogLevel.Error) ServiceLog.Error(exception, message);
      else ServiceLog.Warning(exception, message);
   }

   public void Dispose() {}
}
