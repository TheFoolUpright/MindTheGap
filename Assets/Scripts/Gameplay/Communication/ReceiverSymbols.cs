
public static class ReceiverSymbols
{
    // Receiver symbol identifiers.
    // These strings must match the Symbol Id entries in every
    // ReceiverDisplay's Symbol Sprites list (Explorer prefab + Navigator scene).
    public const string Up = "UP";
    public const string Down = "DOWN";
    public const string Left = "LEFT";
    public const string Right = "RIGHT";
    public const string Enemy = "ENEMY";
    public const string Resource = "RESOURCE";
    public const string Return = "RETURN";
    public const string Approve = "APPROVE";
    public const string Disapprove = "DISAPPROVE";
    public const string Cancel = "CANCEL";
    public const string Question = "QUESTION";

    public static bool IsValidSymbol(string symbol)
    {
        switch (symbol)
        {
            case Up:
            case Down:
            case Left:
            case Right:
            case Enemy:
            case Resource:
            case Return:
            case Approve:
            case Disapprove:
            case Cancel:
            case Question:
                return true;

            default:
                return false;
        }
    }
}
