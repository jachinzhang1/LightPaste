using System;

namespace LightPaste
{
    internal sealed class Notice : Exception
    {
        public Notice(string message) : base(message)
        {
        }
    }
}
