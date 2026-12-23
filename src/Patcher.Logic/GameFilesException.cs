using System;

namespace DeSwitcher.Patcher.Logic
{
    public sealed class GameFilesException : Exception
    {
        public const int ExitCode = 5;

        public GameFilesException() : base(Loc.T("game.verify"))
        {
        }
    }
}
