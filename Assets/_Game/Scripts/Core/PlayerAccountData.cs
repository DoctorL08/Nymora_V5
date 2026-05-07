using System;

/// <summary>
/// Données persistantes d'un compte joueur — sérialisées en JSON via JsonUtility (PlayerPrefs).
/// Tous les champs ajoutés ici sont automatiquement sauvegardés et chargés par AccountManager.
/// </summary>
[Serializable]
public class PlayerAccountData
{
    // ── Identité ─────────────────────────────────────────────────────────
    public string username    = "";   // clé unique (minuscules)
    public string displayName = "";   // affiché en jeu / Photon NickName

    // ── Progression (valeurs de base — à étendre) ────────────────────────
    public int mmr        = 1000;
    public int rank       = 0;        // 0 = non classé

    // Phase 5.4 — Solde de Nymos (monnaie virtuelle in-game). Init à 0, persisté via AccountManager.
    public int nymos      = 0;
    public int totalGames = 0;
    public int wins       = 0;
    public int forfeits   = 0;        // Phase 4.2 — comptage explicite des abandons

    // ── Deck actif ───────────────────────────────────────────────────────
    /// <summary>
    /// Nom du DeckData ScriptableObject actif (lookup via Resources.Load au besoin).
    /// Vide = pas de deck sauvegardé.
    /// </summary>
    public string selectedDeckId = "";

    // Phase 4.5.3 — collection des decks sauvegardés (sérialisée en JSON via DeckSaveManager)
    // Le pattern "field string JSON pour collection complexe" garantit la compatibilité
    // avec JsonUtility et facilite les migrations futures sans casser la structure existante.
    public string savedDecksJson = "";

    // Phase 5.1 — collection XP par classe (sérialisée en JSON via ClassProgressionManager)
    // Le pattern "field string JSON pour collection complexe" garantit la compatibilité
    // avec JsonUtility et facilite les migrations futures sans casser la structure existante.
    public string classProgressionJson = "";

    // Phase 5.3 — Stats par classe (victoires) sérialisées en JSON via AchievementManager.
    // Permet de tracker l'achievement "Polyvalence" sans modifier l'agencement existant.
    public string winsPerClassJson = "";

    // Phase 5.3 — IDs des achievements débloqués (pas de re-déclenchement après reload).
    public string unlockedAchievementIdsJson = "";

    // Phase 5.5 — Clan du compte (sérialisé en JSON via ClanManager).
    // Vide = aucun clan. V0 mock local — pas de partage entre comptes/machines.
    public string clanJson = "";

    // Phase 5.6 — Loadout cosmétique (sérialisé en JSON via CosmeticManager).
    // Map CosmeticType → cosmetic id équipé. Vide = tous les types sur leur défaut.
    public string cosmeticLoadoutJson = "";

    // ── Métadonnées ──────────────────────────────────────────────────────
    public long createdAt   = 0;   // Unix timestamp UTC (secondes)
    public long lastLoginAt = 0;

    // ── Helpers ──────────────────────────────────────────────────────────
    public int Losses => totalGames - wins;

    public float WinRate => totalGames > 0 ? (float)wins / totalGames : 0f;
}
