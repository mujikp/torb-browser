namespace TORB;
internal sealed class PagePreparationException(string stage, Exception cause) : Exception(stage, cause)
{
    internal string ErrorCode => Message + "." + InnerException!.GetType().Name;
}
