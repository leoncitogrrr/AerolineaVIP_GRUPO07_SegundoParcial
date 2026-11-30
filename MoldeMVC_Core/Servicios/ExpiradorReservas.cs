namespace MoldeMVC_Core.Servicios
{
    // Cada minuto libera los asientos de las reservas PENDIENTES que ya vencieron (retención de 24 h)
    public class ExpiradorReservas : BackgroundService
    {
        private readonly IServiceScopeFactory _fabrica;
        private readonly ILogger<ExpiradorReservas> _logger;

        public ExpiradorReservas(IServiceScopeFactory fabrica, ILogger<ExpiradorReservas> logger)
        {
            _fabrica = fabrica;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _fabrica.CreateScope();
                    var servicio = scope.ServiceProvider.GetRequiredService<ServicioReservas>();
                    var n = await servicio.ExpirarVencidasAsync();
                    if (n > 0) _logger.LogInformation("Se expiraron {Cantidad} reservas vencidas.", n);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No se pudieron expirar las reservas vencidas (¿MongoDB apagado?).");
                }

                try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
                catch (TaskCanceledException) { }
            }
        }
    }
}
