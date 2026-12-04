namespace MOD_4Vv0iN
{
    /// <summary>
    /// Local <c>Mod_4Vv0iN</c> InitModMain looks up <c>MOD_4Vv0iN.ModMain</c> (folder SoleID),
    /// not the Melon assembly name. Bridges into Runtime Melon startup.
    /// </summary>
    public class ModMain
    {
        public void Init()
        {
            ArcaneRuntime.RuntimeMod.StartFromHost("ModMain");
        }

        public void Destroy()
        {
            ArcaneRuntime.RuntimeMod.StopFromHost("ModMain");
        }
    }
}
