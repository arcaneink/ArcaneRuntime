namespace ArcaneRuntime
{
    /// <summary>
    /// Official Workshop/Local entry (GGBH InitModMain). Melon OnApplicationStart does not
    /// run for Melons LoadDll'd after Core.Start — Fatury uses the same ModMain pattern.
    /// </summary>
    public class ModMain
    {
        public void Init()
        {
            RuntimeMod.StartFromHost("ModMain");
        }

        public void Destroy()
        {
            RuntimeMod.StopFromHost("ModMain");
        }
    }
}
