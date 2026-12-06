namespace MiNet.Data.Services
{
    public sealed class ChatOperationException : Exception
    {
        public int StatusCode { get; }

        public ChatOperationException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }
    }
}
