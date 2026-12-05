/// <summary>
/// Маскировка героя-нежити (сюжетная сцена). Active ставит StoryDirector: без него (обычная сцена) жители
/// реагируют как раньше. Лицо скрыто, если надета одежда с hidesFace (капюшон).
/// </summary>
public static class PlayerDisguise
{
    public static bool Active;
    static PlayerInventory inv;

    public static bool FaceHidden
    {
        get
        {
            if (inv == null)
            {
                var pc = UnityEngine.Object.FindFirstObjectByType<PlayerCombat>();
                inv = pc != null ? pc.Inventory : null;
            }
            return inv != null && inv.Worn != null && inv.Worn.hidesFace;
        }
    }
}
