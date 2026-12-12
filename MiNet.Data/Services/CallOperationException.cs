namespace MiNet.Data.Services
{
    public sealed class CallOperationException : Exception
    {
        public int StatusCode { get; }

        public CallOperationException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }
    }
}
