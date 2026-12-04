using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace apiBukLitoprocess.Tests;

/// <summary>
/// Mock de Buk que responde según la URL de la petición (a diferencia de
/// FakeBukHttpMessageHandler, que siempre devuelve la misma respuesta).
///
/// Se puede usar con una función que decide la respuesta por petición, o con un
/// diccionario de fragmento de URL → (estado, cuerpo). Si ningún fragmento coincide,
/// responde 404. Guarda las peticiones de forma segura para hilos y lleva el máximo de
/// peticiones simultáneas observadas, para probar límites de concurrencia.
/// </summary>
public class FakeBukRutasHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, (HttpStatusCode, string)> _responder;
    private readonly TimeSpan _retraso;
    private int _enCurso;
    private int _maximoSimultaneas;

    /// <summary>PathAndQuery de cada petición recibida, en orden de llegada.</summary>
    public ConcurrentQueue<string> Peticiones { get; } = new();

    /// <summary>Máximo de peticiones atendidas al mismo tiempo, contando todas las rutas.</summary>
    public int MaximoSimultaneas => Volatile.Read(ref _maximoSimultaneas);

    /// <summary>Cuenta las peticiones cuyo PathAndQuery contiene <paramref name="fragmento"/>.</summary>
    public int Contar(string fragmento) => Peticiones.Count(p => p.Contains(fragmento));

    /// <param name="responder">Decide estado y cuerpo JSON para cada petición.</param>
    /// <param name="retraso">Espera dentro de SendAsync para que las peticiones se traslapen.</param>
    public FakeBukRutasHttpMessageHandler(
        Func<HttpRequestMessage, (HttpStatusCode, string)> responder,
        TimeSpan? retraso = null)
    {
        _responder = responder;
        _retraso = retraso ?? TimeSpan.FromMilliseconds(10);
    }

    /// <param name="rutas">
    /// Fragmento de URL → respuesta. Se usa el primer fragmento contenido en PathAndQuery,
    /// probando primero los más largos. Sin coincidencia responde 404.
    /// </param>
    public FakeBukRutasHttpMessageHandler(
        IDictionary<string, (HttpStatusCode, string)> rutas,
        TimeSpan? retraso = null)
        : this(CrearResponder(rutas), retraso)
    {
    }

    private static Func<HttpRequestMessage, (HttpStatusCode, string)> CrearResponder(
        IDictionary<string, (HttpStatusCode, string)> rutas)
    {
        var ordenadas = rutas.OrderByDescending(r => r.Key.Length).ToList();
        return request =>
        {
            var ruta = request.RequestUri!.PathAndQuery;
            foreach (var (fragmento, respuesta) in ordenadas)
            {
                if (ruta.Contains(fragmento))
                {
                    return respuesta;
                }
            }
            return (HttpStatusCode.NotFound, """{"errors":["No encontrado"]}""");
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Peticiones.Enqueue(request.RequestUri!.PathAndQuery);

        var enCurso = Interlocked.Increment(ref _enCurso);
        ActualizarMaximo(enCurso);
        try
        {
            if (_retraso > TimeSpan.Zero)
            {
                await Task.Delay(_retraso, cancellationToken);
            }

            var (statusCode, body) = _responder(request);
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
        finally
        {
            Interlocked.Decrement(ref _enCurso);
        }
    }

    private void ActualizarMaximo(int valor)
    {
        int actual;
        do
        {
            actual = Volatile.Read(ref _maximoSimultaneas);
            if (valor <= actual)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref _maximoSimultaneas, valor, actual) != actual);
    }
}
