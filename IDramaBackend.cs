using System;
using System.Collections.Generic;

namespace ArcaneRuntime
{
    internal interface IDramaBackend
    {
        string Name { get; }
        bool IsBusy();
        bool SessionActive { get; }
        void AsContinuation(Action action);
        void OpenIllustrated(string text, IList<string> options, Action<ConfDramaOptionsItem> onPick, string backgroundKey, DramaSession session);
        void Pump();
        int OptionIndex(ConfDramaOptionsItem opt);
        void AbandonSessions(string reason);
    }
}
