using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA RECHERCHE GENERIQUE DES SURVEILLANCES DE RIG v2 : les dossiers qu'une nature de diligence propose a la relance (RSURV), a
/// l'injonction (ISURV) ou a la radiation d'office (MOFSURV). Lot 43 du plan-0b5d53ce (09/12/2026, conv-750).
///
/// SOURCE (ancien RIG) : Outils\DLL\RigMetier\Surveillances\NatureDiligence.parametre.cs.
///   - LA REQUETE DE POPULATION n'est pas dans le code : c'est le parametre SqlSelect de la nature dans la base du greffe
///     (NATURE_DILIGENCE_PARAM, par processus et numero de relance, :876 ; ISURV et MOFSURV sans le leur reprennent celle de la relance 1,
///     :879-881), et la liste de ses colonnes le parametre Select (type Sql). Lue dans RIG_DEV le 09/12/2026 (lot43-rigdev\resultats2.txt) :
///     elle est ecrite en noms V2 (DOSSIER_RCS, INSCRIT_PM, EXERCICE...). La V3 la joue TELLE QUELLE, lue dans la base du greffe, precedee de
///     tables communes du meme nom (<see cref="EnNomsV3Async"/>) : DOSSIER_RCS et ACTION_RCS sont rcs.Dossier et rcs.Action, leurs colonnes
///     rendues sous leur nom V2 par leur carte (ModeleNeuf) ; les autres tables sont celles de v2.* ;
///   - LE FILTRE (_ConstruireSqlRechercheRig, :870-1242) : <see cref="Sql"/> le porte ligne a ligne -- types de dossier, operations de
///     l'entreprise (AfficherOpeEntreprise), intervalles de dates par nature, relance N (jointure sur la relance precedente echue), relance 1
///     (pas de diligence en cours de la nature), procedures collectives, prevention, injonction deja faite, levee de mention (radiation),
///     SDCA, jetons SAGREM / SDIVBE / S123-136-1, commissaire aux comptes (SRCAP) et diligences exclues ; la requete « select top N ... GROUP BY
///     ... ORDER BY DSSRC_ID_DSRCS » (:1235-1240) ;
///   - LES CRITERES de l'ecran (<see cref="CriteresParDefaut"/>) : GetCriteresRechercheSurveillanceByNatDil (CriteresRechercheSurveillance.cs:
///     554-686), ceux qu'OPE_RECHERCHE_CRITERES (:56) pose avant toute saisie, et testExistenceDiligenceRcsActive pour la relance
///     (OPE_RESULTATS.cs:75) ;
///   - APRES LA REQUETE (_GetResultatRechercheRig, :1243-1370) : un dossier par ligne, ses exercices (SDCA) et sa divergence (SDIVBE) ; la
///     divergence d'une autre nature est ignoree ; SPERT garde ses deux exercices (idExer1, idExer2) ; la liste par numero de gestion.
///     SRCAP a plusieurs exercices (NombreDCA) : les bilans consecutifs dont les fonds propres sont sous la moitie du capital (<see cref="SousLaMoitieDuCapital"/>) ;
///   - UNE NATURE DONT LES INDICATEURS VIENNENT D'INFOGREFFE (parametre DataSet, NatureDiligence.indicateurs.cs:14-18) : RechercheSurveillancesV2.Infogreffe.cs.
/// NON REPRIS (nomme) :
///   - le delai supplementaire des exercices SDCA (:1310-1330) : leur ecran (Relances DCA) garde sa propre recherche ;
///   - le fichier Excel de numeros importe : les ecrans « Relances » et « Injonctions des surveillances » cherchent par surveillance et par numero de gestion.
/// </summary>
internal static partial class RechercheSurveillancesV2
{
    /// <summary>Les processus de la recherche (CodeProcessusSurveillance.cs:9-19) : la radiation d'office vaut MOFSURV (le code de
    /// PROC_ROFSURV), pas ROFSURV ; ses parametres sont sous MOFSURV dans RIG_DEV (SqlSelect de S123-124, S123-131...).</summary>
    internal const string Relance = "RSURV", Injonction = "ISURV", Radiation = "MOFSURV";

    /// <summary>Une ligne de NATURE_DILIGENCE_PARAM.</summary>
    internal sealed record Parametre(string? Processus, string? Type, string Code, int? Ordre, string Valeur);

    /// <summary>Une nature de diligence, son type de gestion (NATURE_DILIGENCE_GESTION : INJ, RELROF) et ses parametres, dans l'ordre de la
    /// table (RIG v2 les charge sans tri).</summary>
    internal sealed record Nature(string Code, string? Gestion, IReadOnlyList<Parametre> Parametres)
    {
        /// <summary>GetParametreValeur(code, codeProcessus, numOrdre) (NatureDiligence.parametre.cs:628-639, 652-665) : le premier parametre
        /// de ce processus, a ce numero d'ordre (sans numero : NADIP_NUM_ORDRE vide).</summary>
        internal string? ParProcessus(string code, string processus, int? ordre = null)
            => Parametres.FirstOrDefault(p => Egal(p.Code, code) && Egal(p.Processus, processus) && p.Ordre == ordre)?.Valeur;

        /// <summary>GetParametreValeur(code, typeParametre, numRelance) (:641-651, 666-679) : par type, tous processus confondus.</summary>
        internal string? ParType(string code, string type, int? ordre = null)
            => Parametres.FirstOrDefault(p => Egal(p.Code, code) && Egal(p.Type, type) && p.Ordre == ordre)?.Valeur;

        /// <summary>IsIndicateursFromInfogreffe (NatureDiligence.cs:86-88, indicateurs.cs:14-18).</summary>
        internal bool IndicateursInfogreffe => ParType("DataSet", "Infogreffe") is not null;

        internal bool DivergenceBe => Code is "SDIVBE47" or "SDIVBE47-1" or "SDIVBE48";

        private static bool Egal(string? a, string b) => string.Equals(a?.Trim(), b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Une lecture (un SELECT seul) de la base du greffe : dans la transaction d'un geste (GesteEnCours.LireAsync) ou pour une liste (<see cref="Dans"/>) -- la liste
    /// montree et la relance jouee sont ainsi la MEME recherche.</summary>
    internal delegate Task<SqlDataReader> Lecture(string sql, CancellationToken ct, params SqlParameter[] parametres);

    /// <summary>Les lectures d'une liste, hors d'un geste.</summary>
    internal static Lecture Dans(SqlConnection baseGreffe) => (sql, ct, parametres) => Greffes.LectureV2.LireAsync(baseGreffe, sql, ct, parametres);

    private static async Task<object?> ScalaireAsync(Lecture lire, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        await using var r = await lire(sql, ct, parametres);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetValue(0) : null;
    }

    /// <summary>La nature <paramref name="code"/> et ses parametres (NATURE_DILIGENCE_PARAM de la base du greffe).</summary>
    internal static Task<Nature> NatureAsync(GesteEnCours geste, string code, CancellationToken ct) => NatureAsync(geste.LireAsync, code, ct);

    internal static async Task<Nature> NatureAsync(Lecture lire, string code, CancellationToken ct)
    {
        var parametres = new List<Parametre>();
        await using (var r = await lire("""
            SELECT CodeProcessus, TypeParametre, Nom, Ordre, Valeur
            FROM rcs.ReglageDiligence WHERE Niveau = 'Nature' AND NatureDiligence = @n ORDER BY Id
            """, ct, new SqlParameter("@n", code)))
            while (await r.ReadAsync(ct))
                parametres.Add(new Parametre(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetString(2),
                    r.IsDBNull(3) ? null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture), r.IsDBNull(4) ? "" : r.GetString(4)));
        var gestion = await ScalaireAsync(lire, """
            SELECT GestionDiligence FROM rcs.NatureDiligence WHERE Code = @n
            """, ct, new SqlParameter("@n", code)) as string;
        return new Nature(code, gestion?.Trim(), parametres);
    }

    /// <summary>eModeRechercheExercices (NONE, ALL, PREC) et eModeRechercheDatesExercices (NONE, JUSQUA_CE_JOUR, DU_AU).</summary>
    internal enum ModeExercices { Aucun, Tous, Precedants }
    internal enum ModeDates { Aucun, JusquaCeJour, DuAu }

    /// <summary>eTypeDateInterval, par nature (CriteresRechercheSurveillance.cs:654-664).</summary>
    internal enum Intervalle { Aucun, CessationUnAn, CessationDeuxAns, DissolutionTroisAns, MentionDeuxMois, ImmatCinqAns, SansActiviteDeuxAns, DateCloture }

    /// <summary>Les criteres de la recherche (CriteresRechercheSurveillance) que le filtre lit.</summary>
    internal sealed class Criteres
    {
        public IReadOnlyList<string> TypesDossier { get; init; } = [];
        public bool Eirl { get; init; }
        public bool EnCessation { get; init; }
        public ModeExercices ModeCessation { get; init; }
        public bool EnDissolution { get; init; }
        public ModeExercices ModeDissolution { get; init; }
        public bool ProvSansActivite { get; init; }
        public bool SocietesExpirees { get; init; }
        public bool RadieesOffice { get; init; }
        public string UniOuPluri { get; init; } = "";
        public bool UniquementCac { get; init; }
        public int DelaiSupp { get; init; }
        public Intervalle Intervalle { get; init; }
        public DateTime? DateDu { get; init; }
        public DateTime? DateAu { get; init; }
        public bool ExclureNotification { get; init; }
        public int NumRelance { get; init; } = 1;
        public bool SeulementDejaRelance { get; init; }
        public bool InclureProcedure { get; init; }
        /// <summary>ExclureDossierEnRjOuPlan (CritereRecherche) : écarte les dossiers en sauvegarde, en redressement ou en plan, même quand
        /// les procédures collectives sont incluses.</summary>
        public bool ExclureRjOuPlan { get; init; }
        public ModeDates ModeDates { get; init; }
        public int NbDernierExer { get; init; }
        public bool RelancerExerPrecedantDepose { get; init; }
        public DateTime? ClotureDu { get; init; }
        public DateTime? ClotureAu { get; init; }
        public int NombreMax { get; init; } = 999999;
    }

    /// <summary>
    /// GetCriteresRechercheSurveillanceByNatDil(nature, processus == ISURV, processus == ROFSURV) (CriteresRechercheSurveillance.cs:554-686) :
    /// les criteres que l'ecran de la surveillance pose avant toute saisie, au plus <paramref name="nombreMax"/> dossiers.
    /// </summary>
    /// <paramref name="depuis"/> : la date « Du » de l'ecran, que RIG v2 n'exige que pour SRCAP (« Date de clôture », OPE_SRCAP) : sa requete la lit toujours.
    internal static Criteres CriteresParDefaut(Nature n, string processus, DateTime jour, int nombreMax, DateTime? depuis = null)
    {
        var injonction = processus == Injonction;
        var radiation = processus == Radiation;
        string? Critere(string code) => n.ParType(code, "CritereRecherche");
        var types = (Critere("TypeDossier") ?? "").Split(',');
        var typesDossier = new List<string>();
        if (types.Contains("A")) typesDossier.Add("A1");
        if (types.Contains("B")) typesDossier.Add("B1");
        if (types.Contains("C")) typesDossier.Add("C1");
        if (types.Contains("D")) typesDossier.Add("D1");
        if (types.Contains("AC")) typesDossier.Add("AC");
        static int Entier(string? v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ? x : 0;
        var jusqua = Critere("JusquaCeJourOuPeriode");
        var cessPrec = Critere("CessActivitePrec");
        var dissPrec = Critere("EnDissolutionPrec");
        var sdca = n.Code == "SDCA";
        static ModeExercices Mode(string? v) => v switch { "ALL" => ModeExercices.Tous, "PREC" => ModeExercices.Precedants, _ => ModeExercices.Aucun };
        var intervalle = n.Code switch
        {
            "S123-129-2" => Intervalle.CessationUnAn, "S123-130" => Intervalle.CessationDeuxAns, "S123-131" => Intervalle.DissolutionTroisAns,
            "S123-136" => Intervalle.MentionDeuxMois, "S123-171" => Intervalle.ImmatCinqAns, "SSAC2A" => Intervalle.SansActiviteDeuxAns,
            "SRCAP" => Intervalle.DateCloture, _ => Intervalle.Aucun,
        };
        var nbRelancesMax = int.TryParse(Critere("NbRelancesMax"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max) ? max : 1;
        // « Ne sélectionner que les sociétés déjà relancées » : vrai en injonction et en radiation (:673-677) ; en radiation d'une gestion RELROF,
        // le parametre SeulementDejaRelanceParDefaut de la radiation (:675-677).
        var dejaRelance = injonction || radiation;
        if (n.Gestion == "RELROF" && radiation) dejaRelance = n.ParProcessus("SeulementDejaRelanceParDefaut", Radiation) == "1";
        var numRelance = injonction ? nbRelancesMax + 1 : 1;
        if (n.DivergenceBe) numRelance = 2;
        if (radiation) numRelance = n.DivergenceBe ? 3 : 2;
        return new Criteres
        {
            TypesDossier = typesDossier,
            UniquementCac = Critere("UniquementSocietesAvecCommissaireAuCompte") == "1",
            DelaiSupp = Entier(Critere("DelaiSupplementaire")),
            NbDernierExer = Entier(Critere("NbDernierExercARelancer")),
            ModeDates = string.IsNullOrEmpty(jusqua) ? ModeDates.Aucun : jusqua == "1" ? ModeDates.JusquaCeJour : ModeDates.DuAu,
            RelancerExerPrecedantDepose = Critere("RelancerExercPrecExercDejaDepose") == "1",
            UniOuPluri = Critere("UniOrPluri") ?? "",
            EnCessation = sdca ? cessPrec is not (null or "" or "NONE" or "1") : cessPrec == "1",
            ModeCessation = sdca ? Mode(cessPrec) : ModeExercices.Aucun,
            EnDissolution = sdca ? dissPrec is not (null or "" or "NONE" or "1") : dissPrec == "1",
            ModeDissolution = sdca ? Mode(dissPrec) : ModeExercices.Aucun,
            ProvSansActivite = Critere("ProvSansActivite") == "1",
            SocietesExpirees = Critere("SocieteExpiree") == "1",
            RadieesOffice = Critere("RadieeOffice") == "1",
            Intervalle = intervalle,
            DateAu = intervalle == Intervalle.Aucun ? null : jour,
            DateDu = intervalle == Intervalle.DateCloture ? depuis : null,
            // « Exercices clos du ... » (SDCA) : la meme date de l'ecran ; sans elle, tous les exercices, comme RIG v2.
            ClotureDu = sdca ? depuis : null,
            SeulementDejaRelance = dejaRelance,
            NumRelance = numRelance,
            InclureProcedure = Critere("InclureDossierAvecProcedure") == "1",
            ExclureRjOuPlan = Critere("ExclureDossierEnRjOuPlan") == "1",
            NombreMax = nombreMax,
        };
    }

    /// <summary>DBDateTime.ToSQL et DBDate.ToSQL (RigTools\SQL\DBObject.cs:540-542, 489-491) : la date ecrite dans le SQL comme RIG v2.</summary>
    private static string DateHeure(DateTime d) => $"convert(DateTime2, '{d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)}', 121)";
    private static string Date(DateTime d) => $"convert(DateTime, '{d.ToString("yyyy-MM-dd 00:00:00", CultureInfo.InvariantCulture)}', 102)";
    private static string Texte(string s) => "'" + s.Replace("'", "''") + "'";

    /// <summary>
    /// La requete RIG v2 de la recherche, en noms V2 : _ConstruireSqlRechercheRig (NatureDiligence.parametre.cs:870-1242), ligne a ligne. Rend
    /// (resultats, comptage), ou null sans parametre SqlSelect (RIG v2 : « aucune requete possible », la recherche est vide).
    /// <paramref name="codesLeveeRadiation"/> : le parametrage du greffe CodeMentionLeveeRadiation (radiation seulement, :1124-1135).
    /// </summary>
    internal static (string Resultats, string Comptage)? Sql(Nature n, Criteres c, string processus, bool testExistenceDiligenceActive, DateTime maintenant,
                                                            IReadOnlyList<string> codesLeveeRadiation)
    {
        const string nl = "\r\n";
        var isurvOuRof = processus is Injonction or Radiation;
        var requete = n.ParProcessus("SqlSelect", processus, isurvOuRof ? 1 : c.NumRelance);
        if (string.IsNullOrEmpty(requete) && isurvOuRof) requete = n.ParProcessus("SqlSelect", Relance, 1);
        if (string.IsNullOrEmpty(requete)) return null;
        requete = nl + requete + nl;
        var nature = n.Code;
        var w = new StringBuilder();
        var innerDili = "";
        // UnCritereSelectionne (CriteresRechercheSurveillance.cs:416-419) : les types de dossier sont toujours poses par l'ecran.
        {
            w.Append(" WHERE (dossier.DSSRC_TYPE_RCS = '").Append(string.Join("' or dossier.DSSRC_TYPE_RCS = '", c.TypesDossier)).Append("')").Append(nl);
            if (n.ParType("AfficherOpeEntreprise", "CritereRecherche") == "1")
            {
                if (!c.Eirl) w.Append(" AND dossier.DSSRC_EIRL = 0 ").Append(nl);
                if (!c.EnCessation) w.Append(" AND dossier.DSSRC_DATE_CESSATION is null ").Append(nl);
                else if (c.ModeCessation == ModeExercices.Precedants) w.Append("""
                     AND ( DSSRC_DATE_CESSATION IS NULL
                     OR ( DSSRC_DATE_CESSATION IS NOT NULL
                             AND DSSRC_DATE_CESSATION > EXRCC_DATE_CLOTURE
                             AND NOT EXISTS (SELECT 1 FROM ACTION_RCS WITH (NOLOCK) INNER JOIN DILIGENCE_RCS ON DLGRC_ID_ACTRC = ACTRC_ID_ACTRC
                                             WHERE ACTRC_ID_DSRCS = DSSRC_ID_DSRCS AND DLGRC_NATURE_DILIGENCE = 'SCES421' AND DLGRC_ETAT_DILIGENCE = 1 AND DLGRC_ETAT_RELANCE > 0)
                             AND NOT EXISTS (SELECT 1 FROM MENTION_OBSERVATION WITH (NOLOCK) WHERE MNTOB_ID_DSRCS = DSSRC_ID_DSRCS AND MNTOB_CODE_MENTION = 'CES40')))
                    """).Append(nl);
                if (!c.EnDissolution) w.Append(" AND dossier.INSPM_DATE_DISSOLUTION is null ").Append(nl);
                else if (c.ModeDissolution == ModeExercices.Precedants)
                    w.Append(" AND ( INSPM_DATE_DISSOLUTION IS NULL OR ( INSPM_DATE_DISSOLUTION IS NOT NULL AND INSPM_DATE_DISSOLUTION > EXRCC_DATE_CLOTURE )) ").Append(nl);
                if (!c.ProvSansActivite && nature != "SSAC2A") w.Append(" AND dossier.DSSRC_PROVISOIREMENT_SANS = 0 ").Append(nl);
                if (!c.SocietesExpirees && nature != "SDUREE")
                    // RIG v2 lit dossier.INSPM_EXPIRATION_PM ; la requete ISURV de SDBE ne rend plus cette colonne (reglage de RIG_DEV) : lue dans sa table, memes dossiers.
                    w.Append(" AND NOT EXISTS (SELECT 1 FROM INSCRIT_PM AS expiree WHERE expiree.INSPM_ID_DSRCS = dossier.DSSRC_ID_DSRCS AND expiree.INSPM_EXPIRATION_PM <= GETDATE()) ").Append(nl);
                if (c.UniOuPluri == "UNI") w.Append(" AND dossier.INSPM_ASSOCIE_UNIQUE = 1 ").Append(nl);
                else if (c.UniOuPluri == "PLURI") w.Append(" AND dossier.INSPM_ASSOCIE_UNIQUE = 0 ").Append(nl);
            }
            if (c.UniquementCac)
                w.Append(" AND EXISTS( SELECT DRGNT_FONCTION_DIRIGEANT FROM DIRIGEANT WHERE DRGNT_FONCTION_DIRIGEANT in ('CC', 'CCT', 'CCS') AND DRGNT_SUPPRIME = '0' AND DRGNT_ID_DSRCS = dssrc_id_dsrcs) ").Append(nl);
            // Les intervalles de dates (:942-1017) : DateAu = aujourd'hui pour les natures a intervalle, DateDu vide.
            var d = c.DelaiSupp.ToString(CultureInfo.InvariantCulture);
            string Borne(string expr, DateTime? du, DateTime? au)
            {
                var s = "";
                if (du is { } x) s += $" AND ({expr} >= CONVERT(DATETIME, {DateHeure(x)}, 103))" + nl;
                if (au is { } y) s += $" AND ({expr} <= CONVERT(DATETIME, {DateHeure(y)}, 103))" + nl;
                return s;
            }
            switch (c.Intervalle)
            {
                case Intervalle.CessationUnAn: w.Append(Borne($"DATEADD(M, {d}, DATEADD(YYYY, 1, DSSRC_DATE_FORMALITE_CESS))", c.DateDu, c.DateAu)); break;
                case Intervalle.CessationDeuxAns: w.Append(Borne($"DATEADD(M, {d}, DATEADD(YYYY, 2, DSSRC_DATE_FORMALITE_CESS))", c.DateDu, c.DateAu)); break;
                case Intervalle.DissolutionTroisAns:
                    requete = requete.Replace("{0}", Borne($"DATEADD(M, {d}, DATEADD(YYYY, 3, INSPM_DATE_FORMALITE_DISSOLUTION))", c.DateDu, c.DateAu))
                                     .Replace("{1}", Borne($"DATEADD(M, {d}, INSPM_DATE_EXPIRATION_PRORO_DISS)", c.DateDu, c.DateAu));
                    break;
                case Intervalle.MentionDeuxMois: w.Append(Borne($"DATEADD(M, {d}, DATEADD(MM, 2, DSSRC_DATE_FORMALITE_CESS))", c.DateDu, c.DateAu)); break;
                case Intervalle.ImmatCinqAns:
                    requete = requete.Replace("{0}", Borne($"DATEADD(M, {d}, DATEADD(MM, 57, DSSRC_DATE_IMMAT))", c.DateDu, c.DateAu))
                                     .Replace("{1}", Borne($"DATEADD(M, {d}, DATEADD(MM, 57, DateDebut))", c.DateDu, c.DateAu));
                    break;
                case Intervalle.SansActiviteDeuxAns: w.Append(Borne($"DATEADD(M, {d}, DATEADD(YYYY, 2, DSSRC_DATE_IMMAT))", c.DateDu, c.DateAu)); break;
                case Intervalle.DateCloture: requete = requete.Replace("{0}", DateHeure(c.DateDu ?? DateTime.MinValue)); break;
            }
            if (c.ExclureNotification) w.Append(" AND NOT EXISTS ( SELECT 1 FROM HORS_RESSORT WHERE IdDossier = dssrc_id_dsrcs) ").Append(nl);
            // Relance N > 1 : la relance precedente, echue (:1027-1063).
            if (c.NumRelance != 1)
            {
                var (etatRel, numOrdreRel) = c.NumRelance switch { 2 => ("2", "1"), 3 => ("4", "2"), 4 => ("6", "3"), _ => ("", "") };
                var ignorer = n.ParProcessus("IgnorerExistenceRelance", processus) == "1";
                var caseAffichable = n.ParProcessus("AfficherChbxDejaRelance", processus) == "1";
                if (!ignorer && (!caseAffichable || c.SeulementDejaRelance))
                {
                    innerDili = nature == "SDCA"
                        ? $" INNER JOIN DILIGENCE_RCS WITH (NOLOCK) ON DILIGENCE_RCS.DLGRC_ID_DLGRC = EXRCC_ID_DLGRC and DLGRC_NATURE_DILIGENCE = '{nature}' and DLGRC_ETAT_DILIGENCE = 1 and DLGRC_ETAT_RELANCE = {etatRel}" + nl
                        : "INNER JOIN ACTION_RCS WITH (NOLOCK) ON Dossier.DSSRC_ID_DSRCS = ACTION_RCS.ACTRC_ID_DSRCS" + nl
                          + $"INNER JOIN DILIGENCE_RCS WITH (NOLOCK) ON DILIGENCE_RCS.DLGRC_ID_ACTRC = ACTION_RCS.ACTRC_ID_ACTRC and DLGRC_NATURE_DILIGENCE = '{nature}' and DLGRC_ETAT_DILIGENCE = 1 and DLGRC_ETAT_RELANCE = {etatRel}" + nl;
                    innerDili += $"INNER JOIN RELANCE_RCS WITH (NOLOCK) ON RLCRC_ID_DLGRC = DLGRC_ID_DLGRC and RLCRC_NUM_ORDRE = {numOrdreRel} and RLCRC_DATE_LIMITE < {Date(maintenant)} ";
                }
            }
            else if (testExistenceDiligenceActive)
                w.Append(nature == "SDCA"
                    ? $"\tAND (EXRCC_ID_EXRCC not in (SELECT EXRCC_ID_EXRCC FROM EXERCICE INNER JOIN DILIGENCE_RCS ON DLGRC_ID_DLGRC = EXRCC_ID_DLGRC WHERE DLGRC_ETAT_DILIGENCE = 1 AND DLGRC_ETAT_RELANCE > 0 AND DLGRC_NATURE_DILIGENCE = '{nature}'))"
                    : $"\tAND (DSSRC_ID_DSRCS not in (SELECT ACTRC_ID_DSRCS FROM ACTION_RCS INNER JOIN DILIGENCE_RCS ON DLGRC_ID_ACTRC = ACTRC_ID_ACTRC WHERE DLGRC_ETAT_DILIGENCE = 1 AND DLGRC_ETAT_RELANCE > 0 AND DLGRC_NATURE_DILIGENCE = '{nature}'))")
                 .Append(nl);
            // Les procedures collectives (:1083-1103).
            if (!c.InclureProcedure)
            {
                var ext = nature == "SDCA" ? "DCA" : "RCS";
                w.Append($"""
                    -- pas de procédure collective
                    AND (  (not exists (select 1 from PROCEDURE_COLLECTIVE where PRCLL_ID_DSRCS = DSSRC_ID_DSRCS)
                         and isnull(rtrim(ltrim(DSSRC_PROCEDURE_PC)), '') = ''
                         and not exists(select 1 from MENTION_OBSERVATION WITH (NOLOCK) INNER JOIN CODE_MENTION WITH(NOLOCK) on R_CODEMENTIO_VALEUR = MNTOB_CODE_MENTION
                                 where MNTOB_ID_DSRCS = DSSRC_ID_DSRCS and R_CODEMENTIO_TYPE_MENTION = 'P'))
                        or(exists (select* from PROCEDURE_COLLECTIVE where PRCLL_ID_DSRCS = DSSRC_ID_DSRCS)
                         and not exists(select 1 from PROCEDURE_COLLECTIVE INNER JOIN CODE_SOLUTION WITH (NOLOCK) ON PRCLL_CODE_SOLUTION = R_CODESOLUTI_VALEUR
                                 and R_CODESOLUTI_SURVEILLANCE_{ext} = 0 where PRCLL_ID_DSRCS = DSSRC_ID_DSRCS)
                         and not exists(select 1 from PROCEDURE_COLLECTIVE INNER JOIN CODE_CLOTURE WITH (NOLOCK) ON PRCLL_CODE_CLOTURE = R_CODECLOTUR_VALEUR
                                 and R_CODECLOTUR_SURVEILLANCE_{ext} = 0 where PRCLL_ID_DSRCS = DSSRC_ID_DSRCS)))
                    """).Append(nl);
            }
            // Les dossiers en sauvegarde, redressement ou plan (NatureDiligence.parametre.cs, RIG v2 2026.6.6) : s'ajoute au filtre precedent, quel que soit InclureProcedure.
            if (c.ExclureRjOuPlan)
                w.Append("""
                    AND NOT EXISTS (SELECT 1 FROM PROCEDURE_COLLECTIVE PCRJPLAN WITH (NOLOCK)
                         WHERE PCRJPLAN.PRCLL_ID_DSRCS = DSSRC_ID_DSRCS AND PCRJPLAN.PRCLL_DATE_CLOTURE IS NULL
                         AND ((PCRJPLAN.PRCLL_DATE_SOLUTION IS NULL AND PCRJPLAN.PRCLL_DATE_TRAITEMENT_SORTIE_CRISE IS NULL AND PCRJPLAN.PRCLL_DATE_OUVERTURE IS NULL AND PCRJPLAN.PRCLL_DATE_SAUVEGARDE IS NOT NULL)
                              OR PCRJPLAN.PRCLL_CODE_SOLUTION LIKE 'CS%' OR PCRJPLAN.PRCLL_CODE_SOLUTION LIKE 'CT%' OR PCRJPLAN.PRCLL_CODE_SOLUTION LIKE 'PL%'
                              OR (PCRJPLAN.PRCLL_DATE_SOLUTION IS NULL AND PCRJPLAN.PRCLL_DATE_OUVERTURE IS NOT NULL)))
                    """).Append(nl);
            // La prevention non cloturee (:1105-1108), toujours.
            w.Append("AND not exists (select 1 from PREVENTION WITH (NOLOCK) where PREVE_ID_DSRCS = DSSRC_ID_DSRCS and PREVE_DATE_CLOTURE is null)").Append(nl);
            // L'injonction deja faite (:1109-1131).
            if (processus == Injonction)
                w.Append(nature == "SDCA"
                    ? "AND NOT EXISTS ( SELECT 1 FROM RELANCE_RCS REL WHERE REL.RLCRC_ID_DLGRC = EXRCC_ID_DLGRC AND REL.RLCRC_TYPE_RELANCE = 'IDCA' AND RLCRC_ID_INSTN is not null AND EXRCC_ID_DLGRC is not null)"
                    : $"AND NOT EXISTS ( SELECT 1 FROM RELANCE_RCS REL INNER JOIN DILIGENCE_RCS ON DLGRC_ID_DLGRC = RLCRC_ID_DLGRC INNER JOIN ACTION_RCS ON ACTRC_ID_ACTRC = DLGRC_ID_ACTRC WHERE ACTRC_ID_DSRCS = DSSRC_ID_DSRCS AND REL.RLCRC_TYPE_RELANCE = '{CodeTypeRelance(nature)}' and RLCRC_ID_INSTN is not null)")
                 .Append(nl);
            // La levee de mention d'une radiation (:1132-1150) : DelaiLeveeMention (CritereMetier, 45 jours sans lui, :557-574).
            var delaiLevee = int.TryParse(n.ParType("DelaiLeveeMention", "CritereMetier")?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var dl) ? dl : 45;
            if (processus == Radiation && delaiLevee > 0 && codesLeveeRadiation.Count > 0)
                w.Append($"AND NOT EXISTS ( SELECT 1 FROM MENTION_OBSERVATION WITH (NOLOCK) WHERE MNTOB_ID_DSRCS = Dossier.DSSRC_ID_DSRCS AND MNTOB_CODE_MENTION IN ({string.Join(", ", codesLeveeRadiation.Select(Texte))}) AND MNTOB_DATE_MENTION >= DATEADD(D, -{delaiLevee}, CONVERT(date, GETDATE())))").Append(nl);
            // SDCA (:1151-1180), jetons SAGREM, SDIVBE, S123-136-1 (:1181-1213), SRCAP (:1214-1220).
            if (nature == "SDCA")
            {
                if (c.ModeDates == ModeDates.JusquaCeJour)
                {
                    w.Append($" AND EXRCC_LIMITE_DEPOT > DATEADD(YEAR, -{c.NbDernierExer}, convert(DateTime, GETDATE(), 102))").Append(nl);
                    if (!c.RelancerExerPrecedantDepose)
                        w.Append(" AND EXRCC_ID_EXRCC NOT IN (SELECT E1.EXRCC_ID_EXRCC FROM EXERCICE E1 WITH (NOLOCK) INNER JOIN EXERCICE E2 ON E1.EXRCC_ID_DSRCS = E2.EXRCC_ID_DSRCS WHERE E1.EXRCC_DATE_CLOTURE < E2.EXRCC_DATE_CLOTURE AND E2.EXRCC_DEPOSE = 1) ").Append(nl);
                }
                else if (c.ModeDates == ModeDates.DuAu)
                {
                    if (c.ClotureDu is { } cd) w.Append($" AND dossier.EXRCC_DATE_CLOTURE >= {DateHeure(cd)} ");
                    if (c.ClotureAu is { } ca) w.Append($" AND dossier.EXRCC_DATE_CLOTURE <= {DateHeure(ca)} ");
                }
                w.Append(c.NumRelance switch
                {
                    1 => " AND (EXRCC_ETAT_DCA like '0%')", 2 => " AND (EXRCC_ETAT_DCA like '2%')", 3 => " AND (EXRCC_ETAT_DCA like '4%')",
                    4 => " AND (EXRCC_ETAT_DCA like '6%')", _ => "",
                }).Append(nl);
            }
            else if (nature == "SAGREM")
                requete = requete.Replace("{JourDelaiMentionSAGREM}", "-" + (25 + c.DelaiSupp).ToString(CultureInfo.InvariantCulture));
            else if (n.DivergenceBe)
                requete = requete.Replace("{JourDelaiApresLRPourRadiation}", "-" + (90 + c.DelaiSupp).ToString(CultureInfo.InvariantCulture));
            else if (nature == "S123-136-1")
                requete = requete.Replace("{JourDelaiMentionS123_136_1}", "-" + (30 + c.DelaiSupp).ToString(CultureInfo.InvariantCulture));
            if (nature == "SRCAP" && c.UniquementCac)
                w.Append(" and exists(select DRGNT_FONCTION_DIRIGEANT from DIRIGEANT where DRGNT_FONCTION_DIRIGEANT in ('CC','CCT','CCS') and DRGNT_SUPPRIME ='0' and DRGNT_ID_DSRCS=dssrc_id_dsrcs) ").Append(nl);
        }
        // Les diligences exclues, toujours (:1222-1233).
        var testExercice = nature == "SDCA" ? " AND (DLGEX_ID_EXRCC IS NULL OR DLGEX_ID_EXRCC = Dossier.EXRCC_ID_EXRCC)" : "";
        w.Append($" AND  NOT EXISTS ( SELECT 1 FROM DILIGENCE_RCS_EXCLUE WITH (NOLOCK) WHERE DLGEX_ID_DSRCS = Dossier.DSSRC_ID_DSRCS AND DLGEX_NATURE_DILIGENCE = {Texte(nature)}{testExercice}) ").Append(nl);

        var select = n.ParType("Select", "Sql") ?? "DSSRC_ID_DSRCS";
        var dossier = "Dossier AS (" + requete + nl + ") " + nl;
        var resultats = dossier + $"select top {c.NombreMax.ToString(CultureInfo.InvariantCulture)} {select} from Dossier " + nl + innerDili + nl + w
                        + "GROUP BY " + select + nl + "ORDER BY DSSRC_ID_DSRCS ASC";
        var comptage = dossier + "select count (distinct DSSRC_ID_DSRCS) as nbElem from Dossier " + nl + innerDili + nl + w;
        return (resultats, comptage);
    }

    /// <summary>NatureDiligence.CodeTypeRelance (NatureDiligence.cs:18-24).</summary>
    internal static string CodeTypeRelance(string nature) => nature switch { "SDBE" => "IDBE", "SDCA" => "IDCA", _ => "I" + nature };

    [GeneratedRegex(@"\b[A-Za-z_][A-Za-z0-9_]*\b", RegexOptions.CultureInvariant)]
    private static partial Regex Mot();

    /// <summary>
    /// La requete <paramref name="sqlV2"/> (« Dossier AS (...) select ... », noms V2) jouable dans la base V3 du greffe : precedee, dans le
    /// meme WITH, d'une table commune par table V2 qu'elle nomme -- une table du modele neuf (DOSSIER_RCS = rcs.Dossier, ACTION_RCS =
    /// rcs.Action...) rendue sous ses noms de colonnes V2, une table v2.* telle quelle. Le texte de RIG v2 n'est pas touche.
    /// </summary>
    internal static async Task<string> EnNomsV3Async(Lecture lire, string sqlV2, CancellationToken ct)
    {
        var tablesV2 = new List<string>();
        await using (var r = await lire("SELECT t.name FROM sys.tables AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id WHERE s.name = 'v2'", ct))
            while (await r.ReadAsync(ct)) tablesV2.Add(r.GetString(0));
        return EnNomsV3(sqlV2, tablesV2);
    }

    [GeneratedRegex(@"\bdbo\.(?=[A-Za-z_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemaDbo();

    /// <summary><see cref="EnNomsV3Async"/> sur la liste <paramref name="tablesV2"/> des tables du schema v2 de la base du greffe. Le schema
    /// « dbo. » que RIG v2 ecrit parfois devant une table (SAGREM dans RIG_DEV : « dbo.DOSSIER_RCS.DSSRC_ID_DSRCS ») est retire : RIG v2 joue
    /// la requete dans le schema dbo de la base du greffe, la table commune du meme nom en tient lieu ici.</summary>
    internal static string EnNomsV3(string sqlV2, IEnumerable<string> tablesV2)
    {
        sqlV2 = SchemaDbo().Replace(sqlV2, "");
        var mots = Mot().Matches(sqlV2).Select(m => m.Value.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        mots.Remove("DOSSIER"); // la table commune de RIG v2 elle-meme
        // D'abord les tables des domaines passes au modele neuf (plan-ed72ac5b) : leur table neuve sous les noms V2 de leurs colonnes. Le dossier, l'action et
        // l'exercice en sont depuis le lot 18 ; les fiches partagees qui restent (l'inscription, le client) ensuite.
        var tables = ModeleNeuf.CommunesPour(t => mots.Remove(t)).ToList();
        foreach (var f in ReglesFichesV3.Fiches)
        {
            var r = f.Recopie;
            if (!mots.Remove(r.TableV2.ToUpperInvariant())) continue;
            // La cle V2 de la fiche : FicheV3.Transfert la met en dernier dans ses colonnes attendues (FichesV3.cs:57).
            var cle = f.Transfert.Colonnes[^1];
            var colonnes = r.Correspondance!.Select(c => $"f.[{c.V3}] AS [{c.V2}]").Prepend($"f.[{r.CleV3 ?? "Id"}] AS [{cle}]");
            tables.Add($"{r.TableV2} AS (SELECT {string.Join(", ", colonnes)} FROM {r.TableV3} AS f)");
        }
        foreach (var nom in tablesV2.Where(t => mots.Contains(t.ToUpperInvariant())).Order(StringComparer.Ordinal))
            tables.Add($"{nom} AS (SELECT * FROM v2.[{nom}])");
        return "WITH " + string.Join(",\r\n", tables.Append(sqlV2));
    }

    /// <summary>Un dossier que la recherche propose : son exercice (SDCA), sa divergence (SDIVBE), ses deux exercices (SPERT).</summary>
    internal sealed record Trouve(int IdDossier, string NumeroGestion, int? IdExercice, int? IdDivergence, int? IdExercice1, int? IdExercice2)
    {
        /// <summary>SDCA : tous les exercices que la recherche remonte pour ce dossier (une ligne par exercice).</summary>
        public IReadOnlyList<int> Exercices { get; init; } = [];
        /// <summary>L'avertissement que la recherche pose elle-meme (une personne decedee qu'Infogreffe signale et que le dossier n'a pas) ; vide sinon.</summary>
        public string Avertissement { get; init; } = "";
        /// <summary>Ce que le courrier dit du signalement (NatureDiligenceRecherche.InfosCourrier, DLGRC_VALEUR_ATTENDUE) ; vide sans lui. SPERT : <see cref="InfosCourrierSpertAsync"/>.</summary>
        public string InfosCourrier { get; init; } = "";
    }

    /// <summary>Le resultat : les dossiers (un par dossier, par numero de gestion), le comptage RIG v2, ou le refus (rien d'ecrit).</summary>
    internal sealed record Resultat(IReadOnlyList<Trouve> Dossiers, int Compte, string? Refus);

    internal static string SansDateDeCloture(string nature) => $"La surveillance {nature} compte les bilans clos depuis une date que vous choisissez, à trois ans au moins : saisissez « {LecteurSurveillancesDossiers.CritereCloture} ».";

    /// <summary>Au mot pres d'OPE_SRCAP.DoVerifier.</summary>
    internal const string DateTropRecente = "Date de clôture trop récente (moins de 3 ans).";

    internal static string SansRequete(string nature) =>
        $"La surveillance {nature} n'a pas de requête de recherche dans la base du greffe (NATURE_DILIGENCE_PARAM, SqlSelect) : RIG v2 n'y trouve aucun dossier, la V3 non plus.";

    internal static string Infogreffe(string nature) =>
        $"Les dossiers de la surveillance {nature} viennent des indicateurs d'Infogreffe, et la base du greffe n'en a aucun : RIG v3 n'appelle pas ce service. Rien n'est écrit pour elle : décochez la ligne.";

    /// <summary>
    /// La recherche de la nature <paramref name="n"/> pour <paramref name="processus"/>, aux criteres de l'ecran : GetResultatRecherche
    /// (NatureDiligence.parametre.cs:753-848) et _GetResultatRechercheRig (:1243-1370). Relance : testExistenceDiligenceRcsActive (OPE_RESULTATS.cs:75).
    /// </summary>
    internal static Task<Resultat> RechercherAsync(GesteEnCours geste, Nature n, string processus, int nombreMax, CancellationToken ct)
        => RechercherAsync(geste.LireAsync, geste.Maintenant, n, processus, nombreMax, ct);

    internal static async Task<Resultat> RechercherAsync(Lecture lire, DateTime maintenant, Nature n, string processus, int nombreMax, CancellationToken ct, DateTime? depuis = null)
    {
        var criteres = CriteresParDefaut(n, processus, maintenant.Date, nombreMax, depuis);
        // OPE_SRCAP.DoVerifier et DoInitEvent : la date de cloture, a trois ans au moins ; sans elle, la requete de RIG v2 tombe en erreur (« convert(datetime, 0001-01-01) »).
        if (criteres.Intervalle == Intervalle.DateCloture && processus == Relance)
        {
            if (depuis is null) return new Resultat([], 0, SansDateDeCloture(n.Code));
            if (depuis > maintenant.Date.AddYears(-3)) return new Resultat([], 0, DateTropRecente);
        }
        if (n.IndicateursInfogreffe && processus == Relance) return await DepuisInfogreffeAsync(lire, n, criteres, ct);
        var codesLevee = processus == Radiation ? await CodesLeveeRadiationAsync(lire, ct) : [];
        var requetes = n.IndicateursInfogreffe && processus == Injonction ? SqlInjonctionInfogreffe(n, criteres) : Sql(n, criteres, processus, processus == Relance, maintenant, codesLevee);
        if (requetes is not { } sql) return new Resultat([], 0, SansRequete(n.Code));
        var comptage = 0;
        await using (var r = await lire(await EnNomsV3Async(lire, sql.Comptage, ct), ct))
            if (await r.ReadAsync(ct)) comptage = r.GetInt32(0);
        var parDossier = new Dictionary<int, Trouve>();
        var ordre = new List<int>();
        var lignes = new List<(int Id, int? Exercice, int? Divergence, int? Exercice1, int? Exercice2)>();
        await using (var r = await lire(await EnNomsV3Async(lire, sql.Resultats, ct), ct))
        {
            var colonnes = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            int? Entier(string col) => colonnes.Contains(col) && r[col] is not DBNull ? Convert.ToInt32(r[col], CultureInfo.InvariantCulture) : null;
            while (await r.ReadAsync(ct)) lignes.Add((Entier("DSSRC_ID_DSRCS")!.Value, Entier("EXRCC_ID_EXRCC"), Entier("DIVER_ID_DIVER"), Entier("idExer1"), Entier("idExer2")));
        }
        foreach (var (id, exercice, divergence, exercice1, exercice2) in lignes)
        {
            if (divergence is { } dv && !await DivergenceDeLaNatureAsync(lire, dv, n.Code, ct)) continue;
            if (!parDossier.TryGetValue(id, out var deja)) ordre.Add(id);
            // La divergence relancee est la premiere par identifiant (GenererLesEditionsRelance : « OrderBy(DIVER_ID_DIVER).FirstOrDefault() »), quel que soit l'ordre des lignes.
            parDossier[id] = deja is null ? new Trouve(id, "", exercice, divergence, exercice1, exercice2) { Exercices = exercice is { } e ? [e] : [] }
                : deja with { IdDivergence = divergence < deja.IdDivergence ? divergence : deja.IdDivergence, Exercices = exercice is { } autre ? [.. deja.Exercices, autre] : deja.Exercices };
        }
        if (n.Code == "SRCAP" && NombreDca(n) is { } nombre && nombre != 1)
        {
            var retenus = await SousLaMoitieDuCapital(lire, ordre, nombre, criteres.DateDu, ct);
            ordre = [.. ordre.Where(retenus.Contains)];
            comptage = ordre.Count;
        }
        return new Resultat(await ParNumeroAsync(lire, ordre.Select(id => parDossier[id]), ct), comptage, null);
    }

    /// <summary>La liste par numero de gestion (:1369).</summary>
    private static async Task<List<Trouve>> ParNumeroAsync(Lecture lire, IEnumerable<Trouve> trouves, CancellationToken ct)
    {
        var dossiers = trouves.ToList();
        var numeros = new Dictionary<int, string>();
        foreach (var lot in dossiers.Select(t => t.IdDossier).Chunk(500))
            await using (var r = await lire($"SELECT Id, NumeroGestion FROM rcs.Dossier WHERE Id IN ({string.Join(",", lot)})", ct))
                while (await r.ReadAsync(ct)) numeros[r.GetInt32(0)] = r.IsDBNull(1) ? "" : r.GetString(1);
        return [.. dossiers.Select(t => t with { NumeroGestion = numeros.GetValueOrDefault(t.IdDossier, "") }).OrderBy(t => t.NumeroGestion, StringComparer.Ordinal)];
    }

    /// <summary>Le critere NombreDCA de la nature (CriteresRechercheSurveillance.cs:572-576), null sans lui.</summary>
    internal static int? NombreDca(Nature n)
        => int.TryParse(n.ParType("NombreDCA", "CritereRecherche"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var nb) ? nb : null;

    /// <summary>
    /// SRCAP : les dossiers dont au moins <paramref name="nombre"/> exercices deposes CONSECUTIFS ont des fonds propres (capitaux propres et autres fonds propres)
    /// sous la moitie du capital social (_GetResultatRechercheRig, NatureDiligence.parametre.cs:1359-1395) ; les exercices, du plus recent au plus ancien, clos depuis
    /// <paramref name="depuis"/> (la date « Du » de l'ecran, vide par defaut) et qui portent leurs chiffres (CHIFFRES_SEUILS).
    /// </summary>
    private static async Task<HashSet<int>> SousLaMoitieDuCapital(Lecture lire, IReadOnlyList<int> dossiers, int nombre, DateTime? depuis, CancellationToken ct)
    {
        var suites = new Dictionary<int, (int EnCours, int Record)>();
        foreach (var lot in dossiers.Chunk(500))
            await using (var r = await lire($"""
                SELECT e.IdDossier, CASE WHEN ISNULL(e.AutresFondsPropres, 0) + ISNULL(e.CapitauxPropres, 0) < ISNULL(e.CapitalSocial, 0) / 2 THEN 1 ELSE 0 END AS Sous
                FROM rcs.Exercice AS e
                WHERE e.IdDossier IN ({string.Join(",", lot)}) AND e.EstDepose = 1 AND e.Monnaie IS NOT NULL AND e.DateCloture >= @depuis
                ORDER BY e.IdDossier, e.DateCloture DESC, e.Id
                """, ct, new SqlParameter("@depuis", System.Data.SqlDbType.Date) { Value = depuis ?? DateTime.MinValue }))
                while (await r.ReadAsync(ct))
                {
                    var (enCours, record) = suites.GetValueOrDefault(r.GetInt32(0));
                    suites[r.GetInt32(0)] = r.GetInt32(1) == 1 ? (enCours + 1, Math.Max(record, enCours + 1)) : (0, record);
                }
        return [.. suites.Where(s => s.Value.Record >= nombre).Select(s => s.Key)];
    }

    /// <summary>La divergence remontee est liee a une diligence de la nature (:1268-1274), sinon RIG v2 l'ignore.</summary>
    private static async Task<bool> DivergenceDeLaNatureAsync(Lecture lire, int idDivergence, string nature, CancellationToken ct)
        => await ScalaireAsync(lire, """
            SELECT 1 FROM rcs.Divergence AS d JOIN rcs.Diligence AS g ON g.IdActionRcs = d.IdAction
            WHERE d.Id = @d AND g.NatureDiligence = @n
            """, ct, new SqlParameter("@d", idDivergence), new SqlParameter("@n", nature)) is not null;

    /// <summary>Parametrage.GetValeursParametrage("CodeMentionLeveeRadiation") : les codes, separes par des points-virgules (:1127-1129).</summary>
    internal static async Task<IReadOnlyList<string>> CodesLeveeRadiationAsync(Lecture lire, CancellationToken ct)
        => (await ScalaireAsync(lire, "SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = 'CodeMentionLeveeRadiation'", ct) as string ?? "")
               .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// La valeur attendue de SPERT (NatureDiligenceRecherche.SetInfosCourrier, NatureDiligence.cs:358-370) : capital social et capitaux propres
    /// des deux derniers exercices deposes (CHIFFRES_SEUILS) ; RIG v2 l'ecrit dans DLGRC_VALEUR_ATTENDUE (PROC_RSURV.cs:189-191). Nombres au
    /// format fr-FR de .NET Framework (separateur des milliers : espace insecable), dates jj/mm/aaaa.
    /// </summary>
    internal static async Task<string> InfosCourrierSpertAsync(GesteEnCours geste, int idExerciceN, int idExerciceN1, CancellationToken ct)
    {
        async Task<(decimal Capital, decimal Propres, DateTime Cloture)?> ChiffresAsync(int idExercice)
        {
            await using var r = await geste.LireAsync("""
                SELECT e.CapitalSocial, e.CapitauxPropres, e.DateCloture
                FROM rcs.Exercice AS e WHERE e.Monnaie IS NOT NULL AND e.Id = @e
                """, ct, new SqlParameter("@e", idExercice));
            if (!await r.ReadAsync(ct)) return null;
            return (r.IsDBNull(0) ? 0m : Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture),
                    r.IsDBNull(1) ? 0m : Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture), r.GetDateTime(2));
        }
        var n = await ChiffresAsync(idExerciceN);
        if (n is null) return "Erreur sur la récupération des données sur le dernier exercice déposé.";
        var n1 = await ChiffresAsync(idExerciceN1);
        if (n1 is null) return "Erreur sur la récupération des données sur l'avant dernier exercice déposé.";
        var fr = (NumberFormatInfo)CultureInfo.GetCultureInfo("fr-FR").NumberFormat.Clone();
        fr.NumberGroupSeparator = " ";
        string Nb(decimal v) => v.ToString("N0", fr);
        return $"Il apparaît que le capital social de la société est de {Nb(n.Value.Capital)}€ alors que les capitaux propres sont de {Nb(n.Value.Propres)}€ "
               + $"dans les comptes clos au {n.Value.Cloture:dd/MM/yyyy} et de {Nb(n1.Value.Propres)}€ au {n1.Value.Cloture:dd/MM/yyyy}";
    }
}
