using System;

namespace VassalAmbitions
{
    /// <summary>Marks a tunable value and gives the comment written next to it in settings.txt.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    internal sealed class SettingAttribute : Attribute
    {
        public readonly string Description;
        public SettingAttribute(string description) { Description = description; }
    }

    /// <summary>
    /// Every tunable number. Defaults are set here; settings.txt in the module folder overrides them
    /// (see SettingsFile). Only public static float and int fields are read from the file.
    /// </summary>
    public static class AmbitionSettings
    {
        /// <summary>
        /// Set by the optional Mod Configuration Menu add-on when it takes over the settings. While true, settings.txt is no longer
        /// re-read at the start of a campaign (it would overwrite what the player set in the options screen).
        /// </summary>
        public static bool ManagedExternally;

        public const string ModVersion = "0.2.0";

        // ---- review and stages
        [Setting("A new ambition must beat the current one by this many points to replace it.")]
        public static float SwitchMargin = 10f;
        [Setting("Discontent at which a clan starts openly complaining (stage 2).")]
        public static float OpenGrievanceAt = 25f;
        [Setting("Discontent at which a clan starts plotting (stage 3).")]
        public static float PlottingAt = 50f;
        [Setting("Discontent at which a clan acts (stage 4).")]
        public static float ActionAt = 75f;

        // ---- ambition scores: content
        [Setting("Content: base score.")]
        public static float ContentBase = 25f;
        [Setting("Content: points per honor trait level.")]
        public static float ContentPerHonor = 12f;
        [Setting("Content: points per point of positive relation with the ruler.")]
        public static float ContentPerPositiveRelation = 0.4f;

        // ---- ambition scores: more fiefs
        [Setting("A clan expects about (tier - this) fiefs.")]
        public static int FiefTierOffset = 2;
        [Setting("More fiefs: points per missing fief.")]
        public static float FiefPerDeficit = 22f;
        [Setting("More fiefs: points per point of negative relation with the ruler.")]
        public static float FiefPerHostileRelation = 0.2f;

        // ---- ambition scores: crown
        [Setting("Crown: minimum clan tier.")]
        public static int CrownMinTier = 4;
        [Setting("Crown: minimum calculating trait level.")]
        public static int CrownMinCalculating = 1;
        [Setting("Crown: points per calculating level.")]
        public static float CrownPerCalculating = 14f;
        [Setting("Crown: bonus when the clan's tier is within 1 of the ruling clan.")]
        public static float CrownTierBonus = 12f;
        [Setting("Crown: points for being the richest clan (scaled by wealth percentile).")]
        public static float CrownWealthWeight = 15f;
        [Setting("Crown: points per point of negative relation with the ruler.")]
        public static float CrownPerHostileRelation = 0.5f;
        [Setting("Crown: penalty per honor level.")]
        public static float CrownPerHonor = 12f;
        [Setting("Crown: points per valor level.")]
        public static float CrownPerValor = 6f;
        [Setting("Crown: points per allied clan leader (relation at or above AllyMinRelation).")]
        public static float CrownPerAlly = 4f;
        [Setting("Relation with another clan leader at which they count as an ally.")]
        public static int AllyMinRelation = 20;
        [Setting("Crown: flat offset (negative makes it rarer).")]
        public static float CrownOffset = -20f;

        // ---- ambition scores: independence
        [Setting("Independence: points per level of LOW honor.")]
        public static float IndependencePerLowHonor = 14f;
        [Setting("Independence: points per point of negative relation with the ruler.")]
        public static float IndependencePerHostileRelation = 0.4f;
        [Setting("Independence: penalty per point of positive relation with the ruler.")]
        public static float IndependencePerPositiveRelation = 0.2f;
        [Setting("Independence: fiefs needed for the compact-domain bonus.")]
        public static int IndependenceMinFiefs = 2;
        [Setting("Independence: compact-domain bonus.")]
        public static float IndependenceFiefBonus = 12f;
        [Setting("Independence: points per valor level.")]
        public static float IndependencePerValor = 3f;
        [Setting("Independence: map distance from the kingdom centre before distance counts.")]
        public static float IndependenceDistanceStart = 80f;
        [Setting("Independence: map distance per extra point.")]
        public static float IndependenceDistanceDivisor = 15f;
        [Setting("Independence: maximum distance bonus.")]
        public static float IndependenceDistanceMax = 15f;
        [Setting("Independence: flat offset (negative makes it rarer).")]
        public static float IndependenceOffset = -15f;

        // ---- discontent target (what discontent drifts towards)
        [Setting("Discontent: baseline every vassal has.")]
        public static float BaseDiscontent = 10f;
        [Setting("Discontent: share of the gap to the target closed each week (0 to 1).")]
        public static float DiscontentDrift = 0.2f;
        [Setting("Discontent: points per point the clan leader dislikes the ruler.")]
        public static float RelationHostileWeight = 0.45f;
        [Setting("Discontent: points removed per point the clan leader likes the ruler.")]
        public static float RelationFriendlyWeight = 0.2f;
        [Setting("Discontent: points per missing fief.")]
        public static float LandDeficitWeight = 14f;
        [Setting("Discontent: points removed per honor level (honorable leaders stay loyal).")]
        public static float HonorLoyaltyWeight = 7f;
        [Setting("Discontent: points per calculating level.")]
        public static float CalculatingWeight = 3f;
        [Setting("Discontent: points per valor level.")]
        public static float ValorWeight = 2f;
        [Setting("Discontent: points when the clan's tier is within 1 of the ruling clan.")]
        public static float PowerPeerWeight = 10f;
        [Setting("Discontent: points per war the kingdom is fighting.")]
        public static float WarWeight = 2f;
        [Setting("Discontent: wars counted at most.")]
        public static int WarCap = 4;
        [Setting("Discontent: points for the poorest clan (scaled by wealth percentile).")]
        public static float PoorWeight = 8f;

        // ---- discontent events
        [Setting("Event: discontent removed per fief the clan gains.")]
        public static float FiefGainedRelief = 20f;
        [Setting("Event: discontent added per fief the clan loses.")]
        public static float FiefLostPenalty = 15f;
        [Setting("Event: discontent added per new war the kingdom enters.")]
        public static float NewWarPenalty = 3f;
        [Setting("Event: discontent added when another clan gains a fief and this clan is short of land.")]
        public static float PassedOverPenalty = 4f;
        [Setting("Event: discontent removed when a clan marries into the ruling clan.")]
        public static float MarriageRelief = 12f;
        [Setting("Event: relation gained with the ruler after a marriage tie.")]
        public static int MarriageRelationGain = 5;

        // ---- petitions (phase 3)
        [Setting("Days before a clan petitions again.")]
        public static int PetitionCooldownDays = 60;
        [Setting("Days a player promise lasts before it counts as broken.")]
        public static int PromiseDays = 90;
        [Setting("Grant: discontent removed.")]
        public static float GrantDiscontentDrop = 30f;
        [Setting("Grant: relation gained with the ruler.")]
        public static int GrantRelationGain = 10;
        [Setting("Refusal: discontent added.")]
        public static float RefuseDiscontentRise = 12f;
        [Setting("Refusal: relation lost with the ruler.")]
        public static int RefuseRelationPenalty = 8;
        [Setting("Promise: discontent removed at once.")]
        public static float PromiseDiscontentDrop = 8f;
        [Setting("Promise: relation gained at once.")]
        public static int PromiseRelationGain = 2;
        [Setting("Kept promise: relation gained.")]
        public static int PromiseKeptRelation = 10;
        [Setting("Kept promise: discontent removed.")]
        public static float PromiseKeptDiscontentDrop = 15f;
        [Setting("Broken promise: relation lost.")]
        public static int BrokenPromiseRelation = 20;
        [Setting("Broken promise: discontent added.")]
        public static float BrokenPromiseDiscontent = 20f;
        [Setting("AI ruler: base chance to grant a fief when it has one to spare.")]
        public static float AiGrantBaseChance = 0.35f;
        [Setting("AI ruler: extra chance per point of relation.")]
        public static float AiGrantPerRelation = 0.005f;
        [Setting("AI ruler: lowest grant chance.")]
        public static float AiGrantMinChance = 0.05f;
        [Setting("AI ruler: highest grant chance.")]
        public static float AiGrantMaxChance = 0.85f;
        [Setting("Lowest relation with another kingdom's ruler a defecting clan will accept.")]
        public static int DefectMinRelation = -10;
        [Setting("Most clans that may defect in one week, across the whole world.")]
        public static int MaxDefectionsPerWeek = 1;

        // ---- independence (phase 4)
        [Setting("A kingdom needs at least this many clans before a breakaway can start.")]
        public static int MinKingdomClans = 4;
        [Setting("Days a plot must exist before it can send an ultimatum (warning time for the player).")]
        public static int MinPlotDays = 21;
        [Setting("Days after an ultimatum before an unanswered one counts as refused.")]
        public static int UltimatumGraceDays = 7;
        [Setting("Days after a breakaway before the same kingdom can lose clans to another.")]
        public static int RebellionCooldownDays = 120;
        [Setting("Most independence plots running at once in the world.")]
        public static int MaxActiveMovements = 3;
        [Setting("Most clans (besides the leader) a plot can recruit.")]
        public static int MaxMovementMembers = 3;
        [Setting("Recruits need at least this much discontent.")]
        public static float RecruitMinDiscontent = 35f;
        [Setting("Recruits need at least this relation with the plot leader.")]
        public static int RecruitMinRelation = 10;
        [Setting("Weekly chance a qualifying clan joins a plot.")]
        public static float RecruitChance = 0.5f;
        [Setting("No breakaway starts while this many kingdoms already exist.")]
        public static int MaxKingdoms = 12;
        [Setting("Relation lost with the old ruler when a clan breaks away by force.")]
        public static int WarRelationPenalty = 30;

        // ---- feature switches (1 = on, 0 = off): handy for finding a mod conflict
        [Setting("1 = clans may petition for land.")]
        public static int EnablePetitions = 1;
        [Setting("1 = clans unhappy about land may defect to another kingdom.")]
        public static int EnableDefection = 1;
        [Setting("1 = clans may break away and found new kingdoms.")]
        public static int EnableIndependence = 1;
        [Setting("1 = clans may claim the throne and start civil wars.")]
        public static int EnableCivilWar = 1;
        [Setting("1 = adds the conversation options (ask, bribe, back).")]
        public static int EnableDialogue = 1;

        // ---- the crown and civil war (phase 5)
        [Setting("A kingdom needs at least this many clans before a claim on the throne can start.")]
        public static int CrownMinKingdomClans = 5;
        [Setting("Most clans (besides the claimant) that can back a claim.")]
        public static int CrownMaxBackers = 4;
        [Setting("Backer score needed to join a claim.")]
        public static float CrownBackerThreshold = 25f;
        [Setting("Backer score: per point of relation with the claimant.")]
        public static float CrownBackerPerClaimantRelation = 0.4f;
        [Setting("Backer score: minus this per point of relation with the ruler.")]
        public static float CrownBackerPerRulerRelation = 0.3f;
        [Setting("Backer score: per point of the backer's own discontent.")]
        public static float CrownBackerPerDiscontent = 0.25f;
        [Setting("Backer score: per unit the claim's strength exceeds the ruling clan's (can be negative).")]
        public static float CrownBackerStrengthWeight = 15f;
        [Setting("Backer score: minus this per honor level.")]
        public static float CrownBackerPerHonor = 8f;
        [Setting("Weekly chance a qualifying clan joins a claim.")]
        public static float CrownBackerChance = 0.6f;
        [Setting("Days a claim must exist before the civil war starts (warning time for the player).")]
        public static int CivilWarMinPlotDays = 28;
        [Setting("Days a civil war runs before it can be decided.")]
        public static int CivilWarMinDays = 30;
        [Setting("Rebels win when they hold at least this share of the kingdom's fiefs (0 to 1).")]
        public static float CivilWarDecisiveShare = 0.75f;
        [Setting("Rebels lose when their share of fiefs falls to this (0 to 1).")]
        public static float CivilWarCollapseShare = 0.10f;
        [Setting("A civil war is settled by fief share after this many days.")]
        public static int CivilWarMaxDays = 200;
        [Setting("Days after a civil war before the same kingdom can have another.")]
        public static int CivilWarCooldownDays = 240;
        [Setting("Most civil wars running at once in the world.")]
        public static int MaxActiveCivilWars = 1;
        [Setting("Relation lost with the ruler by clans that backed a failed claim.")]
        public static int CivilWarBackerRelationPenalty = 20;
        [Setting("Relation lost with the new ruler by the deposed ruling clan.")]
        public static int CivilWarDeposedRelationPenalty = 30;
        [Setting("1 = the claimant of a failed claim is exiled (joins another kingdom or goes independent).")]
        public static int CivilWarExileLosers = 1;
        [Setting("1 = an AI ruling clan that was deposed leaves the kingdom; 0 = it stays as a vassal.")]
        public static int CivilWarExileDeposed = 0;

        // ---- conversation (phase 6)
        [Setting("Bribe cost per clan tier, in denars.")]
        public static int BribeCostPerTier = 400;
        [Setting("Days before the same clan will accept another gift.")]
        public static int BribeCooldownDays = 30;
        [Setting("Bribe: discontent removed.")]
        public static float BribeDiscontentDrop = 15f;
        [Setting("Bribe: relation gained.")]
        public static int BribeRelationGain = 3;
        [Setting("Relation lost when you try to bribe an honorable leader.")]
        public static int BribeInsultRelation = 5;
        [Setting("Backing a plot: relation gained.")]
        public static int BackRelationGain = 10;
        [Setting("Backing a plot: discontent added (it emboldens them).")]
        public static float BackDiscontentRise = 10f;
        [Setting("A leader answers honestly about their ambition if their relation with you is at least this (or they are about to act).")]
        public static int RevealMinRelation = 0;

        // ---- limits (phase 7)
        [Setting("Most breakaways in the whole world per in-game year (a year is 84 days).")]
        public static int MaxBreakawaysPerYear = 2;
        [Setting("Most civil wars in the whole world per in-game year.")]
        public static int MaxCivilWarsPerYear = 1;
        [Setting("Most defections in the whole world per in-game year.")]
        public static int MaxDefectionsPerYear = 6;

        // ---- Diplomacy mod addon
        [Setting("1 = if the Diplomacy mod is loaded, ambitious clans join its rebel factions, and this mod's own breakaways and civil wars are switched off.")]
        public static int UseDiplomacyFactions = 1;
        [Setting("A clan that is plotting and has at most this relation with the ruler joins an abdication faction, whatever its ambition.")]
        public static int DiplomacyAbdicateRelation = -15;
        [Setting("Discontent a clan needs before 'does not want the ruler' sends it to an abdication faction.")]
        public static float DiplomacyHostileMinDiscontent = 45f;
        [Setting("Days before the same clan tries to join or start a Diplomacy faction again.")]
        public static int DiplomacyJoinCooldownDays = 14;
        [Setting("Most clans sent into Diplomacy factions per week, across the world.")]
        public static int DiplomacyMaxActionsPerWeek = 3;
        [Setting("1 = write what the Diplomacy link does (and why it could not) to diplomacy.log in the module folder.")]
        public static int DiplomacyTrace = 1;

        // ---- safety and diagnostics
        [Setting("1 = the mod is on. 0 = it loads but does nothing (no weekly changes, no conversation options): a quick way to test whether a crash comes from this mod.")]
        public static int EnableMod = 1;
        [Setting("1 = write every world-changing action to actions.log BEFORE it runs, so after a crash the last line shows what the mod was doing.")]
        public static int AuditLog = 1;

        // ---- loyalty: ties to the ruler that override a lord's own inclination
        [Setting("Loyalty: relation with the ruler (or the ruler's family) above which a bond of loyalty starts to build. The bond reaches its maximum at relation 100.")]
        public static int LoyaltyMinRelation = 30;
        [Setting("Loyalty: how fully a bond overrides personality. 1 = a perfect bond removes the wish for the crown or independence; 0 = loyalty has no effect.")]
        public static float LoyaltyOverrideStrength = 1f;
        [Setting("Loyalty: share of that override that applies to wanting more land (a land grievance is easier to carry than treason).")]
        public static float LoyaltyFiefShare = 0.5f;
        [Setting("Loyalty: how much the best relation with the ruling clan's other adults adds to the bond (0 to 1).")]
        public static float LoyaltyFamilyWeight = 0.3f;
        [Setting("Loyalty: bond added by a marriage tie to the ruling clan.")]
        public static float LoyaltyMarriageBonus = 0.2f;
        [Setting("Loyalty: discontent removed at a perfect bond.")]
        public static float LoyaltyDiscontentRelief = 15f;
        [Setting("Loyalty: a clan with at least this bond drops its wish for the crown or independence at once (0 to 1).")]
        public static float LoyaltyStandDownBond = 0.6f;
        [Setting("Loyalty: discontent removed when a clan stands down.")]
        public static float LoyaltyStandDownRelief = 15f;
        [Setting("Loyalty: a clan with at least this bond will not join anyone's plot (0 to 1).")]
        public static float LoyaltyNoPlotBond = 0.5f;
        [Setting("Crown backer score: minus this at a perfect bond.")]
        public static float CrownBackerLoyaltyPenalty = 40f;

        // ---- protecting the player's own kingdom
        [Setting("1 = clans may start civil wars for the throne in a kingdom the player rules. 0 = they never do (independence plots and Diplomacy are unaffected).")]
        public static int CivilWarsAgainstPlayerRuler = 1;
        [Setting("A breakaway is called off if it would leave the old kingdom with fewer clans than this (the ruling clan counts).")]
        public static int BreakawayMinClansLeft = 3;
        [Setting("A breakaway is called off if it would leave the old kingdom with fewer fiefs than this.")]
        public static int BreakawayMinFiefsLeft = 4;
    }
}
