
using System.Net.Http.Json;

namespace SmartEmergency.Web.Services.Api
{
    public class ApiClient
    {
        private readonly HttpClient _httpClient;

        public ApiClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<T?> GetAsync<T>(
            string endpoint,
            CancellationToken cancellationToken = default)
            where T : class
        {
            var response = await _httpClient.GetAsync(
                endpoint,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<T>(
                cancellationToken);
        }

        public async Task<TResponse?> PostAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            var response = await _httpClient.PostAsJsonAsync(
                endpoint,
                data,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        public async Task<TResponse?> PutAsync<TRequest, TResponse>(
            string endpoint,
            TRequest data,
            CancellationToken cancellationToken = default)
            where TResponse : class
        {
            var response = await _httpClient.PutAsJsonAsync(
                endpoint,
                data,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<TResponse>(
                cancellationToken);
        }

        public async Task DeleteAsync(
            string endpoint,
            CancellationToken cancellationToken = default)
        {
            var response = await _httpClient.DeleteAsync(
                endpoint,
                cancellationToken);

            response.EnsureSuccessStatusCode();
        }
    }
}
