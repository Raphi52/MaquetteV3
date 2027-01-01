using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QU'UNE MODIFICATION CHANGE A LA SOCIETE ET A SES ETABLISSEMENTS (lot 1 du plan-30d57fd7, 23/12/2026) : forme, objet, sigle, duree, exercice,
/// associe unique, etablissement modifie, ouvert, ferme ou transfere, adresse confidentielle, transmission du patrimoine, mention d'office rapportee.
///
/// SOURCE : les textes, ULT_CMPMNTOBS.cls (:367-420 l'etablissement avant et apres, :540-620 la societe, :1064 TUPA, :1882 l'occultation) ; l'annonce,
/// ULT_GERBODIMR.cls (:583-655 les descriptifs, :763 MDDA, :785 AACT et SACT, :850 TSSM, :880 TUPA, :988 DACR) ; et les lignes ecrites par RIG v2 dans
/// RIG_DEV, lues le 23/12/2026 : FORM 7028266, EXER et OCDOM 6973182, DURE 6983450, MORCA 7026476, MORAP 7014068, TUPA 7021073, OETSC 7000775,
/// FETS 7008066, TETS 6982274, TSSM 6980765, RUE 7007068 et 7014028, ENSE et NOCOM 6987612, MDDA 7019007, DACR 6993835, PEXE 7009992.
/// UN ETABLISSEMENT NE SE MODIFIE PAS SUR PLACE : l'ancien se ferme (AEPM, AEC ou ASM, l'action de fin, l'etat M, T ou F, le rang qui suit les fermes),
/// sa copie porte la modification et l'action.
/// CE QUI MUTE UN FONDS, les fusions et les apports partiels : EcrivainModificationRcs.Fonds.cs.
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    internal const string EtapeSociete = "Société", ChampForme = "Forme juridique", ChampObjet = "Objet social", ChampSigle = "Sigle", ChampCloture = "Clôture de l'exercice",
                          ChampExpiration = "Date d'expiration", ChampPremierExercice = "Clôture du premier exercice",
                          EtapeEtablissements = "Établissements", ChampEtablissements = "Établissements modifiés", ColonneEvenements = "Évènements", ColonneEtablissement = "Établissement",
                          ColonneActivite = "Activité", ColonneNaf = "Code NAF", ColonneNatureActivite = "Nature de l'activité", ColonneEnseigne = "Enseigne", ColonneNomCommercial = "Nom commercial", ColonneDebut = "Date de début", ColonneOrigine = "Origine du fonds", ColonneSalaries = "Salariés (oui ou non)", ColonneDevenir = "Devenir s'il ferme", ColonnePrecision = "Précision du devenir", ColonneFinSalaries = "Fin d'emploi des salariés", ColonneDejaConnu = "Déjà connu (oui ou non)", ColonneGestionAssocie = "N° de gestion", ColonneMemeActivite = "Même activité que la société (oui ou non)", ColonneNomDomaine = "Nom de domaine", ColonneAmbulante = "Activité ambulante (oui ou non)", ColonneActiviteDossier = "Même activité que le dossier (oui ou non)",
                          ChampTupa = "Transmission à l'associé unique (TUPA)", ColonneDenomination = "Dénomination", ColonneForme = "Forme juridique", ColonneSiren = "SIREN",
                          ColonneGreffe = "Greffe", ColonneDepuis = "Associé depuis le", ChampOccultes = "Adresses confidentielles (OCDOM)", ChampRuedi = "Par décision municipale (RUEDI)",
                          ChampCac = "Modification des commissaires aux comptes (CAC)", ChampSansDepot = "Sans dépôt d'actes";

    // Lu par SaisiesLues, un champ statique d'un autre fichier : l'ordre d'initialisation entre fichiers n'est pas garanti, d'ou une propriete.
    private static string[] ChampsSociete => [ChampForme, ChampObjet, ChampSigle, ChampCloture, ChampExpiration, ChampPremierExercice];

    /// <summary>Une valeur qu'on retire (une enseigne, un nom commercial, un sigle) : la case dit « - », vide elle ne change rien.</summary>
    private const string Retiree = "-";

    /// <summary>Les evenements d'un etablissement, et ce que chacun exige de sa ligne.</summary>
    private static readonly Dictionary<string, string[]> EvenementsEtablissement = new(StringComparer.Ordinal)
    {
        ["AACT"] = [ColonneActivite], ["SACT"] = [ColonneActivite], ["AACTS"] = [ColonneActivite], ["ENSE"] = [ColonneEnseigne], ["NOCOM"] = [ColonneNomCommercial], ["SNCOM"] = [],
        ["MDDA"] = [ColonneDebut], ["RUE"] = [ChampVoie, ChampCodePostal, ChampCommune], ["TETS"] = [ChampVoie, ChampCodePostal, ChampCommune], ["TSSM"] = [ChampVoie, ChampCodePostal, ChampCommune],
        ["OETSC"] = [ChampVoie, ChampCodePostal, ChampCommune, ColonneActivite], ["FETS"] = [ColonneEtablissement], ["DACR"] = [ColonneActivite],
        // Un commerçant (MA1, MAC) : son nouvel établissement principal, son nom commercial, son nom de domaine.
        ["TSPP"] = [ChampVoie, ChampCodePostal, ChampCommune], ["NOCOP"] = [ColonneNomCommercial], ["SNCOP"] = [], ["NODET"] = [ColonneNomDomaine],
        // Un établissement secondaire (MB2) et la notification d'un autre greffe (MY) : EcrivainModificationRcs.Secondaire.cs.
        ["OETSL"] = [ChampVoie, ChampCodePostal, ChampCommune, ColonneActivite], ["OETSA"] = [ChampVoie, ChampCodePostal, ChampCommune, ColonneActivite], ["AACT2"] = [ColonneActivite], ["SACTS"] = [ColonneActivite],
        ["ORIG"] = [ColonneOrigine], ["MLGE"] = [], ["MLOG"] = [], ["TEPMH"] = [ChampVoie, ChampCodePostal, ChampCommune], ["TSSEP"] = [ChampVoie, ChampCodePostal, ChampCommune, ColonneGreffe], ["RUEN"] = [ChampVoie, ChampCodePostal, ChampCommune], ["TEPPM"] = [ChampVoie, ChampCodePostal, ChampCommune],
        // Le fonds acheté, apporté, loué, rendu (EcrivainModificationRcs.Fonds.cs).
        ["DAAC"] = [ColonneActivite], ["DAAP"] = [ColonneActivite], ["DALG"] = [ColonneActivite], ["AFDC"] = [], ["AFDCC"] = [], ["ACHA"] = [], ["RELG"] = [], ["RALG"] = [], ["ABDA"] = [ColonneBranche], ["ABDAC"] = [ColonneBranche],
        ["OETSN"] = [ColonneGreffe], ["FETSN"] = [ColonneGreffe], ["TETSN"] = [ColonneGreffe], ["DAN"] = [ColonneGreffe],
    };

    /// <summary>Les evenements de « Autres evenements » dont l'effet sur le dossier se deduit de leur code seul.</summary>
    private static readonly string[] Automatiques = ["RLUNI", "UNIRL", "NAGE", "PROR", "MORCA", "MORAP", "REPAC", "ATIT", "MORCE", "RACT", "MDAP", .. RapportsOfficeRecents];

    /// <summary>Les evenements que RIG v2 depose rarement ou jamais, bien que leur code soit « objet du depot » (RIG_DEV, demandes d'un seul evenement depuis 2025 : OETSC 1
    /// sur 246, FETS 0 sur 129, MORCA 0 sur 309, RLUNI 15 sur 146, AACT 3 sur 48, TETS 5 sur 75, OCDOM 0 sur 55, MDDA 0 sur 36, ENSE 0 sur 19, MBE 23 sur 891) : ils
    /// n'ont un depot que si l'agent saisit les actes deposes. Les autres en ont un, sauf « Sans depot d'actes ».</summary>
    private static readonly HashSet<string> SansDepotHabituel =
        ["OETSC", "FETS", "TETS", "ENSE", "NOCOM", "MDDA", "AACT", "SACT", "AACTS", "MORCA", "MORAP", "RLUNI", "UNIRL", "OCDOM", "RUEDI", "DACR", "REPAC", "PROR", "ASCI", "MBE", "BEFH", "BEF", "SIGL",
         "DOMI", "COLPM", "RUEPP", "TSPP", "NOCOP", "SNCOP", "NODET", "CTEM", "COLL", "NUSA", "NOPA", "RACT", "MORCE", "RUE", "MDAP", .. RapportsOfficeRecents,
         "DAAC", "DAAP", "DALG", "OETSA", "OETSL", "ABDA", "ABDAC", "ACHA", "AFDC", "AFDCC", "MLGE", "MLOG", "TEPMH", "RELG", "RALG", "NODOM", "VENTE", "RESLG"];

    private sealed record LigneEtablissement(int Rang, string[] Codes, string Designation, AdresseSaisie? Adresse, string Nic, string Activite, string Enseigne, string NomCommercial, DateTime? Debut, string Naf, string Nature,
        Domiciliation? Domiciliation, string Origine, bool? Salaries, bool MemeActivite)
    {
        /// <summary>La réponse de l'agent à « Même activité que la société » ; null : il ne la donne pas.</summary>
        public bool? MemeActiviteDite { get; init; }
        /// <summary>Ce que devient un établissement fermé (ETBLS_DESTINATION_ETBLS_CFE) : F fermé, S supprimé, V vendu, A autre.</summary>
        public string Devenir { get; init; } = "F";
        public bool DevenirDit { get; init; }
        /// <summary>Ce que l'agent écrit d'un devenir « autre » (ETBLS_DESTINATION_AUTRE : « Déménagement »), et le jour où l'ancien lieu a cessé d'employer (ETBLS_DATE_CES_EMPLOI_SALARIE : 190 des 806 modifications d'un commerçant depuis 2025).</summary>
        public string Precision { get; init; } = "";
        public DateTime? FinSalaries { get; init; }
        /// <summary>La case « établissement déjà connu » (ETBLS_DEJA_CONNU_TRANSFERT) ; null : l'agent ne dit rien, la V3 la déduit (un début d'activité avec un NIC).</summary>
        public bool? DejaConnu { get; init; }
        /// <summary>Le nom de domaine de l'établissement (NODET) ; « - » : il n'en a plus.</summary>
        public string NomDomaine { get; init; } = "";
        /// <summary>Le greffe d'un établissement hors ressort, ou celui où part le siège d'une société immatriculée chez nous à titre secondaire.</summary>
        public string Greffe { get; init; } = "";
        /// <summary>« - » : la formalité ne dit rien des salariés, ni présents ni absents (6825488, 6946232).</summary>
        public bool SalariesNonDits { get; init; }
        /// <summary>La branche achetée (ABDA, ABDAC) et son début ; l'établissement qu'un avis préalable a annoncé, que la ligne reprend.</summary>
        public string BrancheActivite { get; init; } = "";
        public DateTime? DebutBranche { get; init; }
        public EtablissementActif? Annonce { get; init; }
        /// <summary>L'activité exercée en ambulant, cochée ou décochée avec l'activité (51 des 383 changements d'activité d'un commerçant) ; sans réponse, comme avant.</summary>
        public bool? Ambulante { get; init; }
        /// <summary>La phrase de l'annonce pour le nom commercial (NOCOP, SNCOP) : adjonction, modification ou suppression (ULT_GERBODIMR.cls:1780-1815).</summary>
        public string? PhraseNomCommercial { get; set; }
    }

    private sealed record AssocieUnique(string Denomination, string? Forme, string? Siren, string? Greffe, AdresseSaisie Adresse, string Journal, DateTime Parution, DateTime? Depuis, string? Gestion);

    /// <summary>Un etablissement actif du dossier.</summary>
    private sealed record EtablissementActif(int Id, string Type, string Nic, string Voie, int? IdAdresse, int? IdActivite, int? IdAction, int? Rang);

    /// <summary>Ce que les etapes « Societe », « Etablissements » et les adresses confidentielles changent ; <see cref="Jetons"/> se remplit a l'ecriture, par evenement.</summary>
    private sealed partial class Societe
    {
        public List<(string Code, string Etape, string Champ)> Evenements { get; } = [];
        public string Forme = "", Objet = "", Sigle = "", Cloture = "";
        public DateTime? Expiration, PremierExercice;
        public List<LigneEtablissement> Etablissements { get; } = [];
        public AssocieUnique? Tupa;
        public List<(string Fonction, string Nom, string Prenoms, string Representant)> Occultes { get; } = [];
        /// <summary>Les conjoints declares d'un dirigeant (COLPM) ; <c>Type</c> vide : retire.</summary>
        public List<ConjointDeclare> Conjoints { get; } = [];
        /// <summary>Le commerçant retire son nom d'usage : son annonce le dit supprimé, pas modifié.</summary>
        public bool NomUsageRetire;
        public Dictionary<string, Dictionary<string, string>> Jetons { get; } = new(StringComparer.Ordinal);
        public int? NouveauSiege;
        public (string? Activite, DateTime? Debut, string? NomCommercial) Publie;
        public bool EtablissementTouche;
        public void Jeton(string code, string jeton, string valeur) => (Jetons.TryGetValue(code, out var d) ? d : Jetons[code] = [])[jeton] = valeur;
    }

    private static async Task<Societe> LireSocieteAsync(GesteEnCours geste, DossierModifie dossier, string processus, IReadOnlyCollection<(string Fonction, string Nom)> nouveaux, bool transfert, DateTime jour,
        List<ChampEnErreur> erreurs, List<string> avertissements, bool capital, CancellationToken ct)
    {
        var s = new Societe();
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        async Task AjouterAsync(string code, string etape, string champ)
        {
            if (s.Evenements.Any(e => e.Code == code)) return;
            if (await CompatibleAsync(geste, code, dossier.Types, ct) is { } refus) Rouge(etape, champ, char.ToUpperInvariant(refus[0]) + refus[1..]);
            s.Evenements.Add((code, etape, champ));
        }

        if (S(EtapeSociete, ChampForme) is { Length: > 0 } forme)
        {
            s.Forme = forme.Split(' ')[0].ToUpperInvariant();
            if (await FormeSimplifieeAsync(geste, s.Forme, ct) is not { Length: > 0 } connue || connue == s.Forme && !await ExisteAsync(geste, "ref.FormeJuridique", s.Forme, ct))
                Rouge(EtapeSociete, ChampForme, $"La forme juridique « {forme} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (AS pour une SAS, RL pour une SARL, CI_IM pour une SCI…).");
            else if (await FormeSocieteAsync(geste, dossier.Id, ct) == s.Forme) Rouge(EtapeSociete, ChampForme, $"La société est déjà de forme « {s.Forme} » : saisissez sa nouvelle forme.");
            // Un GAEC qui devient une autre société : l'agent le dit à « Autres évènements » (GAEAR), l'évènement remplace celui de la forme.
            var gaec = ListeSaisie.Lire(S(EtapeAutres, ChampAutres), EtapeAutres, ChampAutres, []).Any(l => l[ColonneEvenement].Trim().ToUpperInvariant() == "GAEAR");
            await AjouterAsync(gaec ? "GAEAR" : "FORM", EtapeSociete, ChampForme);
        }
        if (S(EtapeSociete, ChampObjet) is { Length: > 0 } objet) { s.Objet = objet; await AjouterAsync("MACTM", EtapeSociete, ChampObjet); }
        if (S(EtapeSociete, ChampSigle) is { Length: > 0 } sigle) { s.Sigle = sigle; await AjouterAsync("SIGL", EtapeSociete, ChampSigle); }
        if (S(EtapeSociete, ChampCloture) is { Length: > 0 } cloture)
        {
            if (!DateTime.TryParseExact(cloture + "/2024", ["dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var fin))
                Rouge(EtapeSociete, ChampCloture, $"« {cloture} » n'est pas un jour de clôture : le jour et le mois (31/12).");
            else s.Cloture = fin.ToString("ddMM", CultureInfo.InvariantCulture);
            await AjouterAsync("EXER", EtapeSociete, ChampCloture);
        }
        DateTime? LireDate(string champ)
        {
            if (S(EtapeSociete, champ) is not { Length: > 0 } texte) return null;
            if (Date(texte) is { } d) return d.Date;
            Rouge(EtapeSociete, champ, $"« {EtapeSociete} › {champ} » : date illisible ({texte}).");
            return null;
        }
        if ((s.Expiration = LireDate(ChampExpiration)) is { } expiration)
        {
            if (expiration <= jour) Rouge(EtapeSociete, ChampExpiration, "La date d'expiration de la société doit être après la date du jour.");
            await AjouterAsync("DURE", EtapeSociete, ChampExpiration);
        }
        if ((s.PremierExercice = LireDate(ChampPremierExercice)) is not null) await AjouterAsync("PEXE", EtapeSociete, ChampPremierExercice);

        var actifs = await ActifsAsync(geste, dossier.Id, ct);
        var annonces = await FondsAnnoncesAsync(geste, dossier.Id, ct);
        foreach (var l in ListeSaisie.Lire(S(EtapeEtablissements, ChampEtablissements), EtapeEtablissements, ChampEtablissements, erreurs))
        {
            void RougeLigne(string message) => Rouge(EtapeEtablissements, ChampEtablissements, $"Ligne {l.Rang} : {message}");
            var codes = l[ColonneEvenements].ToUpperInvariant().Split(['+', ',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (codes.Length == 0) { RougeLigne(Manquent([ColonneEvenements])); continue; }
            if (codes.FirstOrDefault(c => !EvenementsEtablissement.ContainsKey(c)) is { } inconnu)
            { RougeLigne($"« {inconnu} » n'est pas un évènement d'établissement que la V3 inscrit : {string.Join(", ", EvenementsEtablissement.Keys)}."); continue; }
            // RIG v2 demande ce que devient l'établissement fermé : fermé 71 fois sur 150 depuis le 01/09/2025, supprimé 58, vendu 21.
            if ((l[ColonneDevenir].Trim().ToLowerInvariant() switch { "" => "", "f" or "fermé" => "F", "s" or "supprimé" => "S", "si" or "repris par le siège" => "SI", "v" or "vendu" => "V", "a" or "autre" => "A", "p" or "reste principal" when dossier.Vers is { DevientSecondaire: true } => DevientPrincipal, "sec" or "devient secondaire" => "SEC", "mgm" or "gérance-mandat" => "MGM", _ => null }) is not { } devenir)
            { RougeLigne($"« {l[ColonneDevenir]} » : l'établissement est fermé, supprimé, vendu ou autre ; un principal transféré peut aussi devenir secondaire."); continue; }
            if (l[ColonnePrecision].Length > 0 && devenir is not ("" or "A")) { RougeLigne("la précision du devenir ne se donne que pour « autre »."); continue; }
            if (l[ColonnePrecision].Length > 0) devenir = "A";
            DateTime? finSalaries = null;
            if (l[ColonneFinSalaries].Length > 0 && (finSalaries = ListeSaisie.Date(l[ColonneFinSalaries])) is null) { RougeLigne($"« {l[ColonneFinSalaries]} » n'est pas une date (jj/mm/aaaa)."); continue; }
            if (codes.Length > 1 && codes.FirstOrDefault(c => Seuls.Contains(c) || PartAilleurs(dossier, c)) is { } seul) { RougeLigne($"« {seul} » se saisit seul sur sa ligne."); continue; }
            var (annonce, refusAnnonce) = AnnonceDe(annonces, codes, l[ColonneAnnonce]);
            if (refusAnnonce is not null) { RougeLigne(refusAnnonce); continue; }
            // La même activité que la société : elle ne se ressaisit pas (6873917, un début d'activité) ; celle d'un fonds annoncé, et son adresse, non plus.
            if (codes.SelectMany(c => EvenementsEtablissement[c]).Distinct().Where(c => l[c].Length == 0 && annonce is null && !(c == ColonneActivite && OuvrePrincipal(codes[0]) && Coche(l[ColonneMemeActivite].ToLowerInvariant()))).ToList() is { Count: > 0 } manquants) { RougeLigne(Manquent(manquants)); continue; }
            if (l[ChampCodePostal].Length > 0 && !(l[ChampCodePostal].Length == 5 && l[ChampCodePostal].All(char.IsAsciiDigit))) { RougeLigne($"« {l[ChampCodePostal]} » n'est pas un code postal : cinq chiffres."); continue; }
            if (l[ChampNic].Length > 0 && !(l[ChampNic] == Retiree && OuvrePrincipal(codes[0])) && !(l[ChampNic].Length == 5 && l[ChampNic].All(char.IsAsciiDigit))) { RougeLigne($"« {l[ChampNic]} » n'est pas un NIC : cinq chiffres."); continue; }
            if (await PersonnesRcs.TypeVoieInconnuAsync(geste, l[ChampTypeVoie], ct) is { } voieInconnue) { RougeLigne(voieInconnue); continue; }
            DateTime? debut = null;
            if (l[ColonneDebut].Length > 0 && (debut = ListeSaisie.Date(l[ColonneDebut])) is null) { RougeLigne($"« {l[ColonneDebut]} » n'est pas une date (jj/mm/aaaa)."); continue; }
            DateTime? debutBranche = null;
            if (l[ColonneDebutBranche].Length > 0 && (debutBranche = ListeSaisie.Date(l[ColonneDebutBranche])) is null) { RougeLigne($"« {l[ColonneDebutBranche]} » n'est pas une date (jj/mm/aaaa)."); continue; }
            var principal = actifs.FirstOrDefault(e => EstPrincipal(e.Type));
            if (OuvrePrincipal(codes[0]) && principal is not null) { RougeLigne($"la société exerce déjà une activité : un début d'activité ({codes[0]}) ne s'inscrit qu'une fois."); continue; }
            if ((codes[0] == "TSSM" || OuvrePrincipal(codes[0])) && actifs.All(e => !EstSiege(e.Type))) { RougeLigne("le dossier n'a pas de siège inscrit (SPM)."); continue; }
            if (codes[0] == "TSSM" && transfert) { RougeLigne($"le siège est déjà transféré à l'étape « {EtapeSiege} »."); continue; }
            if (await EtablissementsRcs.GreffeInconnuAsync(geste, l[ColonneGreffe], ct) is { } greffeInconnu) { RougeLigne(greffeInconnu); continue; }
            var ailleurs = PartAilleurs(dossier, codes[0]);
            if (codes[0] == "TSSEP" && !ailleurs) { RougeLigne($"le transfert du siège et du principal se saisit à l'étape « {EtapeSiege} »."); continue; }
            if (ailleurs && (l[ColonneGreffe].Length == 0 || l[ColonneGreffe].Trim() == await BodaccV2.CodeGreffeAsync(geste, ct))) { RougeLigne("saisissez l'autre greffe, celui qui reçoit le siège."); continue; }
            if (ailleurs && actifs.All(e => dossier.Physique ? !EstPrincipal(e.Type) : !EstSiege(e.Type))) { RougeLigne("le dossier n'a plus de siège ni de principal ouvert ici."); continue; }
            if (l[ColonneGreffe].Length > 0 && !HorsRessort.Contains(codes[0]) && !ailleurs && !(codes[0] == "TSSM" && dossier.Secondaire)) { RougeLigne("le greffe ne se dit que d'un établissement hors ressort, ou du nouveau siège d'une société immatriculée ici à titre secondaire."); continue; }
            if (HorsRessort.Contains(codes[0]) && await RefusHorsRessortAsync(geste, dossier, processus, codes[0], l[ColonneGreffe].Trim(), actifs, ct) is { } refusHorsRessort) { RougeLigne(refusHorsRessort); continue; }
            if (!SansDesignation.Contains(codes[0]) && !ailleurs && Designer(actifs, l[ColonneEtablissement]) is not { Count: 1 }
                // La reprise de l'activité (REPAC) rouvre d'abord le dernier principal : le fonds acheté se pose sur lui (6833562).
                && !(l[ColonneEtablissement].Trim().ToLowerInvariant() is "" or "principal" && Saisi(geste, EtapeAutres, ChampAutres).Contains("REPAC", StringComparison.Ordinal)))
            {
                RougeLigne($"« {(l[ColonneEtablissement].Length == 0 ? "principal" : l[ColonneEtablissement])} » ne désigne pas un établissement ouvert du dossier et un seul : « principal » (vide), « siège », son NIC, ou sa voie. " +
                           $"Ouverts : {string.Join(" ; ", actifs.Select(e => $"{(EstSiege(e.Type) ? "siège" : EstPrincipal(e.Type) ? "principal" : "secondaire")} {e.Nic} {e.Voie}".Trim()))}.");
                continue;
            }
            if (!SansDesignation.Contains(codes[0]) && s.Etablissements.FirstOrDefault(e => e.Codes[0] == "FETS" && string.Equals(e.Designation.Trim(), l[ColonneEtablissement].Trim(), StringComparison.OrdinalIgnoreCase)) is { } dejaFerme)
            { RougeLigne($"cet établissement est déjà fermé par la ligne {dejaFerme.Rang}."); continue; }
            var adresse = l[ChampVoie].Length == 0 ? null : new AdresseSaisie(l[ChampNumeroVoie], l[ChampTypeVoie], l[ChampVoie], l[ChampComplement], l[ChampCodePostal], l[ChampCommune], Avant: l[ColonneAvantVoie]);
            if (await OrigineInconnueAsync(geste, l[ColonneOrigine].ToUpperInvariant(), ct) is { } origineInconnue) { RougeLigne(origineInconnue); continue; }
            if (l[ColonneNaf] != Retiree && await EtablissementsRcs.NafInconnuAsync(geste, l[ColonneNaf].ToUpperInvariant(), ct) is { } nafInconnu) { RougeLigne(nafInconnu); continue; }
            if (l[ColonneNatureActivite] != Retiree && await EtablissementsRcs.NatureInconnueAsync(geste, l[ColonneNatureActivite], ct) is { } natureInconnue) { RougeLigne(natureInconnue); continue; }
            var domiciliation = LireDomiciliation(c => l[c], jour, (_, message) => RougeLigne(message));
            if (domiciliation is not null && codes[0] != "TSSM" && !dossier.Physique) { RougeLigne("l'occupation du local et le domiciliataire se saisissent avec un transfert du siège."); continue; }
            var modifie = new LigneEtablissement(l.Rang, codes, l[ColonneEtablissement], adresse, l[ChampNic], l[ColonneActivite], l[ColonneEnseigne], l[ColonneNomCommercial], debut, l[ColonneNaf].ToUpperInvariant(), l[ColonneNatureActivite], domiciliation, l[ColonneOrigine].ToUpperInvariant(),
                l[ColonneSalaries] is "" or Retiree ? null : Coche(l[ColonneSalaries].ToLowerInvariant()), Coche(l[ColonneMemeActivite].ToLowerInvariant())) { Greffe = l[ColonneGreffe].Trim(), Devenir = devenir.Length > 0 ? devenir : "F", DevenirDit = devenir.Length > 0, Precision = l[ColonnePrecision], FinSalaries = finSalaries, DejaConnu = l[ColonneDejaConnu].Length == 0 ? null : Coche(l[ColonneDejaConnu].ToLowerInvariant()), MemeActiviteDite = (l[ColonneMemeActivite] is { Length: > 0 } meme ? meme : l[ColonneActiviteDossier]) is { Length: > 0 } dite ? Coche(dite.ToLowerInvariant()) : null, Ambulante = l[ColonneAmbulante].Length == 0 ? null : Coche(l[ColonneAmbulante].ToLowerInvariant()), NomDomaine = l[ColonneNomDomaine], SalariesNonDits = l[ColonneSalaries] == Retiree, Annonce = annonce, BrancheActivite = l[ColonneBranche], DebutBranche = debutBranche };
            if (codes.Any(c => c is "NOCOP" or "SNCOP") && Designer(actifs, modifie.Designation).FirstOrDefault() is { } nomme)
            {
                // L'écran d'un commerçant de RIG v2 repart d'un nom vide : son annonce dit toujours « Adjonction », même quand un nom en remplace un autre (92 sur 93 depuis 2025).
                var avant = dossier.Physique ? "" : Lu(await ValeurEtablissementAsync(geste, nomme.Id, "NomCommercial", ct));
                modifie.PhraseNomCommercial = modifie.NomCommercial is "" or Retiree ? "Suppression du nom commercial." : avant.Length == 0 ? "Adjonction du nom commercial." : "Modification du nom commercial.";
            }
            s.Etablissements.Add(modifie);
            foreach (var code in codes) await AjouterAsync(code, EtapeEtablissements, ChampEtablissements);
        }

        foreach (var l in ListeSaisie.Lire(S(EtapeDissolution, ChampTupa), EtapeDissolution, ChampTupa, erreurs))
        {
            void RougeLigne(string message) => Rouge(EtapeDissolution, ChampTupa, $"Ligne {l.Rang} : {message}");
            if (new[] { ColonneDenomination, ChampVoie, ChampCodePostal, ChampCommune, ChampJal, ChampDateJal }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeLigne(Manquent(manquants)); continue; }
            if (s.Tupa is not null) { RougeLigne("une société n'a qu'un associé unique."); continue; }
            if (!await JournalAsync(geste, l[ChampJal].ToUpperInvariant(), ct)) { RougeLigne($"le journal « {l[ChampJal]} » n'existe pas dans RIG v2 (JOURNAL_ANNONCES) : saisissez son code (AF.FR, INFO…)."); continue; }
            if (ListeSaisie.Date(l[ChampDateJal]) is not { } parution) { RougeLigne($"« {l[ChampDateJal]} » n'est pas une date de parution (jj/mm/aaaa)."); continue; }
            if ((await DissolutionAsync(geste, dossier.Id, ct)).Dissolution is { } deja) { RougeLigne($"la société est déjà dissoute depuis le {deja:dd/MM/yyyy}."); continue; }
            if (l[ColonneDepuis].Length > 0 && ListeSaisie.Date(l[ColonneDepuis]) is null) { RougeLigne($"« {l[ColonneDepuis]} » n'est pas une date (jj/mm/aaaa)."); continue; }
            if (await EtablissementsRcs.GreffeInconnuAsync(geste, l[ColonneGreffe], ct) is { } greffeInconnu) { RougeLigne(greffeInconnu); continue; }
            if (l[ColonneForme].Length > 0 && !await ExisteAsync(geste, "ref.FormeJuridique", l[ColonneForme].ToUpperInvariant(), ct)) { RougeLigne($"« {l[ColonneForme]} » n'est pas une forme juridique de la liste."); continue; }
            s.Tupa = new AssocieUnique(l[ColonneDenomination], NulSiVide(l[ColonneForme].ToUpperInvariant()), NulSiVide(l[ColonneSiren].Replace(" ", "", StringComparison.Ordinal)), NulSiVide(l[ColonneGreffe]),
                new AdresseSaisie(l[ChampNumeroVoie], l[ChampTypeVoie], l[ChampVoie], l[ChampComplement], l[ChampCodePostal], l[ChampCommune]), l[ChampJal].ToUpperInvariant(), parution, ListeSaisie.Date(l[ColonneDepuis]), NulSiVide(l[ColonneGestionAssocie].Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant()));
            await AjouterAsync("TUPA", EtapeDissolution, ChampTupa);
        }

        foreach (var l in ListeSaisie.Lire(S(EtapeDomicile, ChampOccultes), EtapeDomicile, ChampOccultes, erreurs))
        {
            if (new[] { ChampFonction, ChampNom }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { Rouge(EtapeDomicile, ChampOccultes, $"Ligne {l.Rang} : {Manquent(manquants)}"); continue; }
            var (fonction, nom) = (l[ChampFonction].ToUpperInvariant(), l[ChampNom]);
            if (!nouveaux.Any(n => n.Fonction == fonction && string.Equals(n.Nom, nom, StringComparison.OrdinalIgnoreCase)) && (await DirigeantsAsync(geste, dossier.Id, fonction, nom, ct)).Count == 0)
            { Rouge(EtapeDomicile, ChampOccultes, $"Ligne {l.Rang} : aucun dirigeant « {fonction} » nommé « {nom} » n'est inscrit au dossier ni n'arrive dans cette modification."); continue; }
            s.Occultes.Add((fonction, nom, l[ChampPrenoms], l[ColonneRepresentantOcculte]));
            await AjouterAsync("OCDOM", EtapeDomicile, ChampOccultes);
        }

        foreach (var l in ListeSaisie.Lire(S(EtapeDirigeants, ChampConjoints), EtapeDirigeants, ChampConjoints, erreurs))
        {
            void RougeLigne(string message) => Rouge(EtapeDirigeants, ChampConjoints, $"Ligne {l.Rang} : {message}");
            if (new[] { ChampFonction, ChampNom, ColonneConjointEst }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { RougeLigne(Manquent(manquants)); continue; }
            if (TypesConjoint.FirstOrDefault(t => string.Equals(t.Dit, l[ColonneConjointEst], StringComparison.OrdinalIgnoreCase)) is not { Dit: { } } type) { RougeLigne($"« {l[ColonneConjointEst]} » : {string.Join(", ", TypesConjoint.Select(t => t.Dit))}."); continue; }
            var memes = (await DirigeantsAsync(geste, dossier.Id, l[ChampFonction].ToUpperInvariant(), l[ChampNom], ct)).Where(d => d.FormePm is null && (l[ChampPrenoms].Length == 0 || string.Equals(d.Prenoms, l[ChampPrenoms], StringComparison.OrdinalIgnoreCase))).ToList();
            if (memes.Count != 1) { RougeLigne(memes.Count == 0 ? $"aucun dirigeant « {l[ChampFonction]} » nommé « {l[ChampNom]} » n'est inscrit au dossier." : $"plusieurs dirigeants s'appellent « {l[ChampNom]} » : donnez ses prénoms."); continue; }
            if (type.Code.Length > 0 && new[] { ColonneConjointCivilite, ColonneConjointNom, ColonneConjointPrenoms }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } absents) { RougeLigne(Manquent(absents)); continue; }
            if (type.Code.Length > 0 && await PersonnesRcs.CiviliteInconnueAsync(geste, l[ColonneConjointCivilite].ToUpperInvariant(), ct) is { } civilite) { RougeLigne(civilite); continue; }
            var naissance = ListeSaisie.Date(l[ColonneConjointNaissance]);
            if (l[ColonneConjointNaissance].Length > 0 && naissance is null) { RougeLigne($"« {l[ColonneConjointNaissance]} » n'est pas une date (jj/mm/aaaa)."); continue; }
            s.Conjoints.Add(new ConjointDeclare(memes[0], type.Code, l[ColonneConjointCivilite].ToUpperInvariant(), l[ColonneConjointNom].ToUpperInvariant(), l[ColonneConjointPrenoms], naissance, NulSiVide(l[ColonneConjointLieu])));
            await AjouterAsync("COLPM", EtapeDirigeants, ChampConjoints);
        }
        await LireFondsSocieteAsync(geste, dossier, s, capital, AjouterAsync, erreurs, avertissements, ct);
        return s;
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string table, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, table, ct)) return false;
        await using var r = await geste.LireAsync($"SELECT 1 FROM {table} WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    private static async Task<List<EtablissementActif>> ActifsAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
        string C(string nom, string type) => colonnes.Contains(nom) ? $"e.{nom}" : $"CAST(NULL AS {type})";
        var liste = new List<EtablissementActif>();
        await using var r = await geste.LireAsync($"""
            SELECT e.Id, RTRIM(e.TypeAdresse), ISNULL(RTRIM({C("Nic", "varchar(5)")}), ''), ISNULL(RTRIM(a.NomVoie), ''), e.IdAdresse, {Import.Etablissements.ActiviteDe("e")}, {C("IdActionOuverture", "int")}, {C("Ordre", "int")}
            FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
            WHERE e.IdDossier = @d AND e.TypeAdresse IN ('SPM', 'EPM', 'EC', 'EPAM', 'EPP', 'APA', 'ESM', 'HRM'){(colonnes.Contains("EstSupprime") ? " AND ISNULL(e.EstSupprime, 0) = 0" : "")}
            ORDER BY e.Id
            """, ct, new SqlParameter("@d", dossier));
        int? Entier(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
        while (await r.ReadAsync(ct)) liste.Add(new EtablissementActif(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), Entier(4), Entier(5), Entier(6), Entier(7)));
        return liste;
    }

    /// <summary>L'établissement principal d'une société (EPM), d'un commerçant (EPP), d'un agent commercial (APA), ou celui qui fait son immatriculation secondaire (ESM).</summary>
    internal static bool EstPrincipal(string type) => type is "EPM" or "EPP" or "APA" or "ESM";

    /// <summary>Le siège de la société (SPM), tenu par un autre greffe pour une immatriculation secondaire (HRM).</summary>
    internal static bool EstSiege(string type) => type is "SPM" or "HRM";

    /// <summary>L'etablissement designe : « principal » (vide), « siège », un NIC, ou le nom de la voie d'un secondaire.</summary>
    private static List<EtablissementActif> Designer(List<EtablissementActif> actifs, string designation) => designation.Trim().ToLowerInvariant() switch
    {
        "" or "principal" => [.. actifs.Where(e => EstPrincipal(e.Type))],
        "siège" or "siege" => [.. actifs.Where(e => EstSiege(e.Type))],
        // « de la République (rang 3) » : deux secondaires de la même voie, ou au même NIC (6810824, 6795521), se distinguent par leur rang au dossier.
        var d => [.. actifs.Where(e => !EstSiege(e.Type) && !EstPrincipal(e.Type) && new[] { e.Nic, e.Voie }.Any(x => x.Length > 0 && (string.Equals(x, d, StringComparison.OrdinalIgnoreCase) || string.Equals($"{x} (rang {e.Rang})", d, StringComparison.OrdinalIgnoreCase))))],
    };

    // ------------------------------------------------------------------ LES ECRITURES

    /// <summary>Le rang d'un etablissement que l'action ferme : le suivant des fermes du dossier (100 001, 100 002... ; 2, 3 quand une reprise ancienne a numerote les siens a partir de 1 : 25 fois sur 25), le meme pour le siege et le principal fermes ensemble.</summary>
    private static async Task<int> RangFermeAsync(GesteEnCours geste, int dossier, int idAction, HashSet<string> colonnes, CancellationToken ct)
    {
        if (!colonnes.Contains("Ordre")) return 100_001;
        var autres = colonnes.Contains("IdActionFermeture") ? " AND ISNULL(IdActionFermeture, 0) <> @a" : "";
        await using var r = await geste.LireAsync($"SELECT ISNULL(MAX(Ordre), 100000) + 1 FROM rcs.Etablissement WHERE IdDossier = @d AND {(colonnes.Contains("EstSupprime") ? "EstSupprime = 1" : "Ordre >= 100000")}{autres}", ct,
            new SqlParameter("@d", dossier), new SqlParameter("@a", idAction));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 100_001;
    }

    /// <summary>Ferme l'etablissement : son ancien type (AEPM, ASM, AEC), l'instant, l'action de fin, l'etat CFE (M modifie, T transfere, F ferme) et sa destination.</summary>
    private static async Task FermerEtablissementAsync(GesteEnCours geste, int dossier, int id, string type, int idAction, string etat, string? destination, CancellationToken ct, LigneEtablissement? dit = null, bool memeRang = false, string precision = "", DateTime? finSalaries = null)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
        // Le siege et le principal d'une societe qui part prennent le meme rang (14 sur 15 : MB1B2, MD1D2).
        var rang = await RangFermeAsync(geste, dossier, etat == "S" && !memeRang ? 0 : idAction, colonnes, ct);
        var valeurs = Present(colonnes, new Dictionary<string, object?>
        {
            ["TypeAdresse"] = type switch { "SPM" => "ASM", "EPM" => "AEPM", "EPP" => "AEPP", "APA" => "AAPA", "ESM" => "AESM", "HRM" => "AHRM", "NQ" => "ANQ", _ => "AEC" }, ["EstSupprime"] = true, ["DateFin"] = geste.Maintenant, ["Ordre"] = rang,
            ["IdActionFermeture"] = idAction, ["Etat"] = etat, ["Destination"] = destination,
        });
        if ((dit?.Precision ?? precision) is { Length: > 0 } sonDevenir && colonnes.Contains("AutreDestination")) valeurs["AutreDestination"] = sonDevenir;
        if ((dit?.FinSalaries ?? finSalaries) is { } fin && colonnes.Contains("DateFinEmploi")) valeurs["DateFinEmploi"] = fin;
        await MettreAJourAsync(geste, "rcs.Etablissement", "Id", id, valeurs, ct);
    }

    /// <summary>L'activite recopiee pour l'etablissement qui remplace le ferme. Recue du guichet unique, elle ne reprend ni permanence, ni resume, ni lieu d'exercice, meme ecrit a la main (6992586, 7014028, 6982274, 6801578) ; hors guichet, elle est gardee telle
    /// quelle (7014068, 7029348). Le transfert du siege et une activite changee lui retirent la nature declaree avant (7004193, 6989879) ; sa date de debut reste (37 activites changees sur 40 depuis le 01/09/2025 ; 6999861).</summary>
    private static async Task<Dictionary<string, object?>> ActiviteRecopieeAsync(GesteEnCours geste, int? ancienne, bool inpi, bool civile, bool transfertSiege, Dictionary<string, object?> change, CancellationToken ct)
    {
        var changee = change.ContainsKey("ActiviteDeclaree");
        // Ce que la formalite d'avant changeait a l'activite (adjonction, depart...) n'est jamais repris : 50 fois sur 50 depuis le 01/09/2025 (6868280).
        var valeurs = new Dictionary<string, object?> { ["Modification"] = null, ["AutreModification"] = null };
        if (inpi) (valeurs["EstPermanente"], valeurs["Resume"], valeurs["AutreNature"], valeurs["LieuExercice"], valeurs["AutreLieuExercice"]) = (false, null, null, null, null);
        // Hors guichet, le resume suit une activite changee d'une societe commerciale (ses 140 premiers caracteres) ; sinon il reste celui d'avant, meme vide
        // (mentions d'office rapportees depuis le 01/09/2025 : 54 gardes sur 54 quand il y en avait un, 78 vides sur 86 quand il n'y en avait pas ; 6871460).
        else if (!civile && change.GetValueOrDefault("ActiviteDeclaree") is string declaree) valeurs["Resume"] = declaree.Length > 140 ? declaree[..140] : declaree;
        if (changee || (inpi && transfertSiege)) valeurs["NatureActivite"] = null;
        foreach (var (cle, valeur) in change) valeurs[cle] = valeur;
        return Present(await EditionsV2.ColonnesAsync(geste, "rcs.Activite", ct), valeurs);
    }

    /// <summary>Ce que la copie d'un etablissement ne reprend pas de l'ancien : son etat, et des reponses de l'ancienne formalite. Le siege n'a ni activite ni salaries a lui ; il est commercial, comme tout
    /// etablissement qui n'est pas le principal d'une societe civile (6978350, 6984688, 7029348 : 0 ; EcrivainImmatriculation, meme regle).</summary>
    private static Dictionary<string, object?> EtablissementNeuf(string type, bool civile, bool transfere = false)
    {
        var valeurs = new Dictionary<string, object?>
        {
            ["EstSupprime"] = false, ["DateFin"] = null, ["IdActionFermeture"] = null, ["Etat"] = null, ["Destination"] = null,
            ["EstAdresseIdentique"] = false, ["EstCommercial"] = !(civile && type == "EPM") && type != "APA", ["CodeAdresseBodacc"] = EstSiege(type) || EstPrincipal(type) ? null : "CPL", ["StatutLocal"] = null,
            // La fin de l'emploi de salariés est celle de l'ancien lieu (0 reprise sur 193), jamais reprise.
            ["EstDejaConnu"] = false, ["DateFinEmploi"] = null,
        };
        // Le domiciliataire d'avant, et le greffe ou il est inscrit, restent a l'ancienne adresse (6980710).
        if (transfere || type is "EPP" or "APA") (valeurs["Domiciliataire"], valeurs["SirenDomiciliataire"], valeurs["RcsDomiciliataire"], valeurs["DateDomiciliation"], valeurs["GreffeDomiciliataire"], valeurs["DateFinDerogation"]) = (null, null, null, null, null, null);
        // Ce que devenait l'ancien lieu, et le commerce ambulant, ne suivent pas un commerçant ailleurs (12 et 3 transferts sur 15).
        if (type is "EPP" or "APA") valeurs["AutreDestination"] = null;
        // Ni une société : la précision du devenir reste à l'ancien siège et à l'ancien principal (0 reprise sur 66 depuis 2025 ; 6915333).
        if (transfere) valeurs["AutreDestination"] = null;
        if (transfere && type is "EPP" or "APA") valeurs["EstAmbulant"] = false;
        // Un secondaire recopie reste commercial, ou non, comme avant (34 sur 34).
        if (!EstSiege(type) && !EstPrincipal(type)) { if (civile) valeurs["EstCommercial"] = false; else valeurs.Remove("EstCommercial"); }
        if (EstSiege(type)) (valeurs["AvecSalarie"], valeurs["SansSalarie"], valeurs["OrigineFonds"]) = (false, false, null);
        return valeurs;
    }

    /// <summary>L'origine du fonds suit l'etablissement recopie (A 58 sur 71, AFA 15 sur 15) ; sans origine, il est cree (23 sur 32).</summary>
    private static async Task<object?> OrigineFondsAsync(GesteEnCours geste, int ancien, CancellationToken ct) => NulSiVide(Lu(await ValeurEtablissementAsync(geste, ancien, "OrigineFonds", ct))) ?? "C";

    /// <summary>Une origine du fonds (ORIGINE_FONDS : C creation, A achat, AP apport, LG location-gerance...) ; null et le refus si elle n'existe pas.</summary>
    private static async Task<string?> OrigineInconnueAsync(GesteEnCours geste, string origine, CancellationToken ct)
    {
        if (origine.Length == 0 || !await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeOrigineFonds", "Code", ct)) return null;
        await using var r = await geste.LireAsync("SELECT 1 FROM rcs.TypeOrigineFonds WHERE Code = @o", ct, new SqlParameter("@o", origine));
        return await r.ReadAsync(ct) ? null : $"l'origine du fonds « {origine} » n'existe pas dans RIG v2 (ORIGINE_FONDS) : C création, A achat, AP apport, LG location-gérance…";
    }

    private static Task MettreAJourAsync(GesteEnCours geste, string table, string colonneId, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => valeurs.Count == 0 ? Task.CompletedTask : geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", valeurs.Keys.Select((c, i) => $"{c} = @v{i}"))} WHERE {colonneId} = @id", ct,
            [.. valeurs.Values.Select((v, i) => new SqlParameter($"@v{i}", v ?? DBNull.Value)), new SqlParameter("@id", id)]);

    /// <summary>La copie d'un etablissement ferme, avec la modification : active, a son rang d'avant, son activite recopiee, l'action.</summary>
    private static async Task<int> RecreerEtablissementAsync(GesteEnCours geste, int ancien, int? idActivite, bool inpi, bool civile, Dictionary<string, object?> activite, Dictionary<string, object?> remplace, CancellationToken ct, bool transfere = false)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
        var type = remplace.GetValueOrDefault("TypeAdresse") as string ?? "";
        // Un siege domicilie dont seule la rue change de nom le reste.
        if (!transfere && type is not ("EPP" or "APA") && Lu(await ValeurEtablissementAsync(geste, ancien, "StatutLocal", ct)) == "D") remplace.TryAdd("StatutLocal", "D");
        foreach (var (cle, valeur) in EtablissementNeuf(type, civile, transfere)) remplace.TryAdd(cle, valeur);
        if (!EstSiege(type) && type != "APA") remplace.TryAdd("OrigineFonds", await OrigineFondsAsync(geste, ancien, ct));
        return await CopierEtablissementAsync(geste, ancien, Present(colonnes, remplace), EstSiege(type) ? null : idActivite, await ActiviteRecopieeAsync(geste, idActivite, inpi, civile, false, activite, ct), ct);
    }

    /// <summary>L'etablissement recopie, et ce qu'il emporte en lignes a lui : l'activite <paramref name="idActivite"/> (<paramref name="activite"/> : ce qui y change), l'origine de son fonds, son précédent exploitant, son nom de
    /// domaine, et ses branches avec les leurs, comme RIG v2 (aucune mutation partagee par deux etablissements de RIG_DEV).</summary>
    private static async Task<int> CopierEtablissementAsync(GesteEnCours geste, int ancien, Dictionary<string, object?> remplace, int? idActivite, Dictionary<string, object?> activite, CancellationToken ct, bool transfere = false)
    {
        var copie = await CopierAsync(geste, "rcs.Etablissement", "Id", ancien, remplace, ct);
        if (idActivite is { } a)
            await CopierAsync(geste, "rcs.Activite", "Id", a, new Dictionary<string, object?>(activite) { ["Niveau"] = EtablissementsRcs.Etablissement, ["IdEtablissement"] = copie }, ct);
        async Task<List<int>> LignesAsync(string table, string deLui)
        {
            var lignes = new List<int>();
            await using var r = await geste.LireAsync($"SELECT Id FROM {table} WHERE IdEtablissement = @e{deLui} ORDER BY Id", ct, new SqlParameter("@e", ancien));
            while (await r.ReadAsync(ct)) lignes.Add(r.GetInt32(0));
            return lignes;
        }
        // Le précédent exploitant suit (AACT 58 sur 75, NOCOM 31 sur 34, ENSE 28 sur 30 depuis 2025), les branches aussi (ENSE 6 sur 7, NOCOM 12 sur 13, ABDAC 4 sur 4).
        foreach (var (table, deLui) in new[] { ("rcs.OrigineFonds", " AND IdActivite IS NULL"), ("rcs.Entourage", " AND IdActivite IS NULL AND EstSupprime = 0"), ("rcs.NomDomaine", " AND ISNULL(Etat, '') <> 'Supprime'") })
            foreach (var ligne in await LignesAsync(table, deLui))
            {
                var sienne = new Dictionary<string, object?> { ["IdEtablissement"] = copie };
                // Ce qui a changé au nom de domaine (ajouté, remplacé) est dit de la formalité qui le change, pas des suivantes.
                if (table == "rcs.NomDomaine") sienne["Etat"] = null;
                // Au nouveau siège, le précédent exploitant est « N » (nouveau) : toujours depuis janvier 2026, 21 fois sur 22 depuis novembre 2025 (6909601, 6859749).
                if (transfere && table == "rcs.Entourage") sienne["ModificationCfe"] = "N";
                await CopierAsync(geste, table, "Id", ligne, sienne, ct);
            }
        foreach (var branche in await LignesAsync("rcs.Activite", " AND Niveau = N'Branche' AND EstSupprimee = 0"))
        {
            var copiee = await CopierAsync(geste, "rcs.Activite", "Id", branche, new Dictionary<string, object?> { ["IdEtablissement"] = copie }, ct);
            foreach (var table in new[] { "rcs.OrigineFonds", "rcs.Entourage" })
                foreach (var ligne in await LignesAsync(table, $" AND IdActivite = {branche}{(table == "rcs.Entourage" ? " AND EstSupprime = 0" : "")}"))
                    await CopierAsync(geste, table, "Id", ligne, new Dictionary<string, object?> { ["IdEtablissement"] = copie, ["IdActivite"] = copiee }, ct);
        }
        return copie;
    }

    /// <summary>Quand l'activité d'un fonds annoncé a commencé, et si elle est permanente.</summary>
    private static async Task<(DateTime? Debut, bool Permanente)> ActiviteAnnonceeAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateDebut, ISNULL(EstPermanente, 0) FROM rcs.Activite WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) ? (r.GetValue(0) as DateTime?, r.GetBoolean(1)) : (null, false);
    }

    private static async Task<string?> ActiviteAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null || !await DemandeClotureeV2.ColonneAsync(geste, "rcs.Activite", "ActiviteDeclaree", ct)) return null;
        await using var r = await geste.LireAsync("SELECT CONVERT(varchar(max), ActiviteDeclaree) FROM rcs.Activite WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>L'activite de la societe : celle que son dossier declare.</summary>
    private static async Task<int?> ActiviteDossierAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Activite WHERE IdDossier = @d AND Niveau = N'Inscrit' ORDER BY Id DESC", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static async Task<object?> ValeurEtablissementAsync(GesteEnCours geste, int id, string colonne, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.Etablissement", colonne, ct)) return null;
        await using var r = await geste.LireAsync($"SELECT {colonne} FROM rcs.Etablissement WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetValue(0) : null;
    }

    private static string Lu(object? valeur) => valeur is DateTime d ? $"{d:dd/MM/yyyy}" : (valeur as string)?.Trim() ?? "";

    private static async Task EcrireEtablissementsAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, DateTime effet, bool inpi, CancellationToken ct)
    {
        Task<string> Ligne(int? adresse) => adresse is { } a ? EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, a, ct) : Task.FromResult("");
        // Deux lignes désignent le même établissement par son NIC : la première l'a déjà recopié sous un autre (6671987), ou lui a pris sa place (6863765).
        var recopies = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var remplaces = new Dictionary<string, EtablissementActif>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in s.Etablissements)
        {
            var actifs = await ActifsAsync(geste, dossier.Id, ct);
            var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
            int? adresse = l.Adresse is { } n ? await AdresseAsync(geste, n.Numero, n.TypeVoie, n.Voie, n.Complement, n.CodePostal, n.Commune, ct, n.Pays, n.Avant) : null;
            if (HorsRessort.Contains(l.Codes[0])) { await EcrireHorsRessortAsync(geste, dossier, idAction, s, l, actifs, ct); continue; }
            if (PartAilleurs(dossier, l.Codes[0])) { await EcrireDepartAsync(geste, dossier, idAction, s, l, actifs, adresse!.Value, inpi, ct); continue; }
            if (OuvrePrincipal(l.Codes[0]) || Ouvertures.Contains(l.Codes[0]))
            {
                var principal = OuvrePrincipal(l.Codes[0]);
                var sonFonds = ReferenceEquals(l, s.LigneFonds) ? s.OrigineFonds : null;
                adresse ??= l.Annonce?.IdAdresse;
                var activite = l.Activite.Length > 0 ? l.Activite : await ActiviteAsync(geste, l.Annonce?.IdActivite, ct) ?? "";
                var debutOuvert = l.Debut ?? (l.Annonce is { } attendu && await ValeurEtablissementAsync(geste, attendu.Id, "DateDebut", ct) is DateTime annonceLe ? annonceLe : effet);
                var siege = actifs.FirstOrDefault(e => EstSiege(e.Type));
                adresse ??= siege?.IdAdresse;
                // Le NIC du siège, sauf s'il vient d'être transféré (4 débuts d'activité sur 4 depuis le 01/04/2025) ou si l'agent le retire (« - ») ; sans NIC, l'établissement n'est pas « déjà connu » (15 sur 15).
                var sonNic = l.Nic == Retiree ? null : NulSiVide(l.Nic) ?? (principal && !s.Etablissements.Any(e => e.Codes.Contains("TSSM")) ? NulSiVide(siege?.Nic) : null);
                var ouvert = await geste.InsererAsync("rcs.Etablissement", "Id", new Dictionary<string, object?>
                {
                    ["IdDossier"] = dossier.Id, ["IdAdresse"] = adresse, ["IdActionOuverture"] = idAction, ["TypeAdresse"] = principal ? "EPM" : "EC",
                    ["Ordre"] = principal ? 1 : await RangOuvertAsync(geste, dossier.Id, ct), ["DateDebut"] = debutOuvert, ["Nic"] = sonNic,
                    ["Enseigne"] = NulSiVide(l.Enseigne), ["NomCommercial"] = NulSiVide(l.NomCommercial), ["OrigineFonds"] = NulSiVide(l.Origine) ?? sonFonds ?? OrigineDe(l.Codes[0]) ?? "C",
                    ["AvecSalarie"] = l.Salaries == true, ["SansSalarie"] = l.Salaries == false,
                    // Pris en location-gérance, il est exploité ainsi (7 OETSL d'origine LG sur 9 depuis 2025, les 2 autres non dits).
                    ["ModeExploitation"] = s.Fonds?.Location == true && sonFonds is not null || l.Origine == "LG" && l.Codes[0] == "OETSL" || l.Codes[0] == "DALG" && sonFonds is "LG" ? "LG" : "D",
                    ["Etat"] = "O", ["Categorie"] = !principal ? "ES" : siege is null || siege.IdAdresse == adresse || string.Equals(await Ligne(siege.IdAdresse), await Ligne(adresse), StringComparison.OrdinalIgnoreCase) ? "SEP" : "EP", ["EstSupprime"] = false,
                    ["EstDejaConnu"] = l.DejaConnu ?? (principal && sonNic is not null), ["EstActiviteIdentique"] = l.MemeActivite, ["EstAdresseIdentique"] = false,
                    // Aucun etablissement ouvert par une societe civile n'est commercial (31 sur 31).
                    ["EstCommercial"] = !dossier.NonCommerciale, ["CodeGreffe"] = await BodaccV2.CodeGreffeAsync(geste, ct),
                    ["CodeAdresseBodacc"] = principal ? null : "CPL", ["EstPremierEnFrance"] = false,
                }, ct);
                // Le fonds annoncé avait déjà son activité, commencée et permanente (101 reprises sur 104).
                var annoncee = l.Annonce?.IdActivite is { } sienneAvant ? await ActiviteAnnonceeAsync(geste, sienneAvant, ct) : (null, false);
                if (activite.Length > 0) await EtablissementsRcs.AjouterActiviteAsync(geste, dossier.Id, ouvert, new Dictionary<string, object?>
                {
                    // Pris en location-gérance, il ne garde pas la date de l'avis de vente (3 DALG sur 3 depuis 2025 ; 6755152).
                    ["DateDebut"] = l.Codes[0] == "DALG" ? null : annoncee.Debut,
                    ["ActiviteDeclaree"] = activite, ["EstAmbulante"] = false, ["EstForaine"] = false, ["EstReglementee"] = false, ["EstPermanente"] = annoncee.Permanente, ["EstSaisonniere"] = false,
                    ["CodeNaf"] = NulSiVide(l.Naf), ["NatureActivite"] = l.Nature == Retiree ? null : NulSiVide(l.Nature),
                }, ct);
                if (principal)
                {
                    await geste.EcrireAsync("UPDATE rcs.Dossier SET EstSansActivite = 0 WHERE Id = @d", ct, new SqlParameter("@d", dossier.Id));
                    s.Publie = (activite, debutOuvert, NulSiVide(l.NomCommercial));
                    s.EtablissementTouche = true;
                }
                s.Jeton(l.Codes[0], principal ? "[ADR_PRI]" : "[ADR_ETAB_MOD]", await Ligne(adresse));
                if (OrigineDe(l.Codes[0]) is not null) await PoserFondsAsync(geste, dossier, idAction, s, l, l.Codes[0], ouvert, principal ? "EPM" : "EC", effet, ct);
                continue;
            }
            var vise = l.Codes[0] == "TSSM" ? actifs.First(e => EstSiege(e.Type)) : Designer(actifs, l.Designation).FirstOrDefault()
                ?? (recopies.TryGetValue(l.Designation.Trim(), out var copie) ? actifs.First(e => e.Id == copie) : remplaces[l.Designation.Trim()]);
            var (ancienneAdresse, ancienneActivite) = (vise.IdAdresse, await ActiviteAsync(geste, vise.IdActivite, ct));
            // Ce qui change avec un transfert se dit au nouveau lieu (6939356).
            var lieu = l.Codes.Contains("TSPP") ? adresse : ancienneAdresse;
            foreach (var code in l.Codes)
                switch (code)
                {
                    case "AACT" or "SACT" or "AACTS" or "AACT2" or "SACTS":
                        s.Jeton(code, "[ACTIVITE_ANC]", ancienneActivite ?? ""); s.Jeton(code, "[ACTIVITE]", l.Activite);
                        s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(lieu));
                        if (EstPrincipal(vise.Type)) s.Publie.Activite = l.Activite;
                        break;
                    case "ENSE":
                        s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(lieu)); s.Jeton(code, "[ENSEIGNE_ANC]", Lu(await ValeurEtablissementAsync(geste, vise.Id, "Enseigne", ct)));
                        s.Jeton(code, "[ENSEIGNE]", l.Enseigne == Retiree ? "" : l.Enseigne);
                        break;
                    case "NOCOM" or "SNCOM" or "NOCOP" or "SNCOP":
                        s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(lieu)); s.Jeton(code, "[NOM_COMM_ANC]", Lu(await ValeurEtablissementAsync(geste, vise.Id, "NomCommercial", ct)));
                        s.Jeton(code, "[NOM_COMM]", l.NomCommercial == Retiree ? "" : l.NomCommercial);
                        break;
                    case "MDDA":
                        s.Jeton(code, "[DATE_ACTIVITE_ANC]", Lu(await ValeurEtablissementAsync(geste, vise.Id, "DateDebut", ct))); s.Jeton(code, "[DATE_ACTIVITE]", $"{l.Debut:dd/MM/yyyy}");
                        if (EstPrincipal(vise.Type)) s.Publie.Debut = l.Debut;
                        break;
                    case "RUEN":
                        s.Jeton(code, "[RUE_MOD_ANC]", await Ligne(ancienneAdresse)); s.Jeton(code, "[RUE_MOD]", await Ligne(adresse));
                        break;
                    case "MLGE" or "MLOG" or "AFDC" or "ACHA" or "ABDA":
                        s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(lieu));
                        break;
                    case "ORIG":
                        s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(lieu)); s.Jeton(code, "[ORIGINE_FONDS_ANC]", await DeveloppeAsync(geste, "rcs.TypeOrigineFonds", Lu(await ValeurEtablissementAsync(geste, vise.Id, "OrigineFonds", ct)), ct));
                        s.Jeton(code, "[ORIGINE_FONDS]", await DeveloppeAsync(geste, "rcs.TypeOrigineFonds", l.Origine, ct));
                        break;
                    case "RUE":
                        s.Jeton(code, "[ADR_ETAB_MOD_ANC]", await Ligne(ancienneAdresse)); s.Jeton(code, "[ADR_ETAB_MOD]", await Ligne(adresse));
                        break;
                    case "NODET":
                        s.Jeton(code, "[NOM_DOMAINE_ETABLISSEMENT]", TexteNomDomaine(await NomDomaineAsync(geste, vise.Id, ct), l.NomDomaine == Retiree ? "" : l.NomDomaine, await Ligne(lieu), effet));
                        break;
                    case "TETS" or "TSPP" or "TEPPM" or "TEPMH":
                        s.Jeton(code, "[IS_PR]", EstPrincipal(vise.Type) ? " principal" : ""); s.Jeton(code, "[ADR_ETAB_TRAN_ANC]", await Ligne(ancienneAdresse)); s.Jeton(code, "[ADR_ETAB_TRAN]", await Ligne(adresse));
                        break;
                    case "TSSM":
                        s.Jeton(code, "[ADR_SIEGE_ANC]", await Ligne(ancienneAdresse)); s.Jeton(code, "[ADR_SIEGE]", await Ligne(adresse));
                        s.NouveauSiege = adresse;
                        break;
                    case "FETS":
                        s.Jeton(code, "[ADR_ETAB_FERME]", await Ligne(ancienneAdresse));
                        break;
                }
            // Le secondaire que le principal transféré vient de remplacer est déjà fermé.
            if (l.Codes[0] == "FETS" && remplaces.ContainsValue(vise)) continue;
            if (l.Codes[0] == "FETS") { await FermerEtablissementAsync(geste, dossier.Id, vise.Id, vise.Type, idAction, "F", l.Devenir, ct, l); continue; }
            if (EstPrincipal(vise.Type)) s.EtablissementTouche = true;
            var remplace = Present(colonnes, new Dictionary<string, object?> { ["IdActionOuverture"] = idAction });
            if (adresse is not null) remplace["IdAdresse"] = adresse;
            if (l.Nic.Length > 0) remplace["Nic"] = l.Nic;
            // D'une société immatriculée ici à titre secondaire, le nouveau lieu n'a pas de NIC tant qu'on ne le dit pas (171 TSSM, 55 TETS depuis 2025).
            else if (l.Codes.Contains("TEPMH") || dossier.Secondaire && l.Codes.Any(c => c is "TETS" or "TSSM" or "TEPPM" or "RUEN")) remplace["Nic"] = null;
            // Un commerçant ou un agent transféré non plus (23 TSPP sans NIC depuis 2025 : 6528113, 6522766, 6518732).
            else if (dossier.Physique && l.Codes.Contains("TSPP")) remplace["Nic"] = null;
            // Le texte de l'origine des fonds ne suit pas un secondaire transféré (4 sur 4 depuis 2024 ; 6906162).
            if (l.Codes.Contains("TETS") && !EstPrincipal(vise.Type)) remplace["TexteOrigine"] = null;
            // Le principal que tenait un autre greffe s'exploite ici : créé, en direct, à notre greffe (8 TEPMH sur 8 depuis 2025).
            if (l.Codes.Contains("TEPMH")) (remplace["CodeGreffe"], remplace["OrigineFonds"], remplace["ModeExploitation"]) = (await BodaccV2.CodeGreffeAsync(geste, ct), "C", "D");
            if (l.Greffe.Length > 0) remplace["CodeGreffe"] = l.Greffe;
            if (l.Enseigne.Length > 0) remplace["Enseigne"] = l.Enseigne == Retiree ? null : l.Enseigne;
            if (l.Codes.Any(c => c is "SNCOM" or "SNCOP") || l.NomCommercial.Length > 0) remplace["NomCommercial"] = l.NomCommercial is "" or Retiree ? null : l.NomCommercial;
            if (l.Debut is { } debut) remplace["DateDebut"] = debut;
            // L'origine d'une branche achetée est la sienne, pas celle de l'établissement.
            if (l.Origine.Length > 0 && !l.Codes.Any(Branche)) remplace["OrigineFonds"] = l.Origine;
            // Le fonds acheté ou repris s'exploite directement, celui qu'on prend en location-gérance comme locataire-gérant (AFDC, ACHA, RALG « D », RELG « LG »).
            if (l.Codes.FirstOrDefault(ChangeDeFonds) is { } nouveauFonds)
            {
                var sien = ReferenceEquals(l, s.LigneFonds) && s.CodeFonds == nouveauFonds;
                remplace["ModeExploitation"] = nouveauFonds == "RELG" && !(sien && s.Fonds is { Location: false }) ? "LG" : "D";
                if (l.Origine.Length == 0 && (sien && (s.Fonds is not null || nouveauFonds != "RALG") ? s.OrigineFonds : OrigineDe(nouveauFonds)) is { } origineNeuve) remplace["OrigineFonds"] = origineNeuve;
            }
            if (l.SalariesNonDits) (remplace["AvecSalarie"], remplace["SansSalarie"]) = (false, false);
            // Mis en location-gérance, l'établissement est exploité par un « loueur de fonds » ; l'agent dit son activité s'il la reformule (20 MLGE sur 21 depuis 2025, 1 GF).
            // Confié en gérance-mandat, il reste exploité comme avant (6986614).
            if (l.Codes.Contains("MLGE") && l.Devenir != "MGM") remplace["ModeExploitation"] = "LF";
            if (l.Salaries is { } salaries) (remplace["AvecSalarie"], remplace["SansSalarie"]) = (salaries, !salaries);
            var transfere = l.Codes.Any(c => c is "TETS" or "TSSM" or "TSPP" or "TEPPM" or "TEPMH");
            // Le principal qui ne bouge pas : « SEP » à l'adresse du siège, « EP » ailleurs (313 recopies sur 313 depuis le 01/09/2025 ; 6868280, 6943605).
            if (!transfere && vise.Type == "EPM" && actifs.FirstOrDefault(e => e.Type == "SPM") is { } sonSiege)
                remplace["Categorie"] = sonSiege.IdAdresse == vise.IdAdresse || string.Equals(await Ligne(sonSiege.IdAdresse), await Ligne(vise.IdAdresse), StringComparison.OrdinalIgnoreCase) ? "SEP" : "EP";
            // Le siege et le principal reunis se separent : le principal devient « EP », le siege « S » (7004193, 6980765, 6982274). Un siege transfere a l'adresse du principal,
            // ou l'inverse, les reunit : « SEP » (6988425 ; 62 TSSM sur 64 a l'adresse du principal, 52 sur 57 ailleurs « S »).
            // Un siège transféré là où commence l'activité (6873917) : le principal qui s'ouvre y est aussi, « SEP ».
            if (transfere && vise.Type is "SPM" or "EPM")
                remplace["Categorie"] = vise.Type == "SPM" && s.Etablissements.Any(e => e.Codes[0] == "DACR" && e.Adresse is null) ? "SEP" : l.Adresse is { } visee && actifs.FirstOrDefault(e => e.Type == (vise.Type == "SPM" ? "EPM" : "SPM")) is { } autre && await MemeAdresseAsync(geste, autre.IdAdresse, visee, ct) ? "SEP"
                    : vise.Type == "SPM" ? "S" : "EP";
            if (vise.Type is "EPP" or "APA" or "ESM") remplace["Categorie"] = "EP";
            if (vise.Type == "HRM") remplace["Categorie"] = "S";
            if (l.Domiciliation is not null) Domicilier(remplace, l.Domiciliation);
            // L'adjonction d'activite d'un secondaire d'une societe civile le dit deja connu (6661751, 6841849) ; d'une commerciale, non (12 sur 13).
            if (dossier.Civile && l.Codes.Contains("AACTS")) remplace["EstDejaConnu"] = true;
            // Un principal transféré là où la société a un secondaire le remplace : déjà connu ; ailleurs, non, et « même activité que la société » suit sauf réponse de l'agent (31 TETS depuis le 01/09/2025 ; 6930893).
            if (l.Codes.Any(c => c is "TETS" or "TEPPM" or "TEPMH"))
            {
                var chezUnSecondaire = l.Nic.Length > 0 && actifs.Any(e => e.Id != vise.Id && !EstSiege(e.Type) && !EstPrincipal(e.Type) && e.Nic == l.Nic);
                remplace["EstDejaConnu"] = chezUnSecondaire;
                if (l.MemeActiviteDite is { } dite) remplace["EstActiviteIdentique"] = dite;
                else if (chezUnSecondaire) remplace["EstActiviteIdentique"] = false;
            }
            if (l.DejaConnu is { } connu) remplace["EstDejaConnu"] = connu;
            remplace = Present(colonnes, remplace);
            var changeActivite = new Dictionary<string, object?>();
            if (l.Codes.Any(c => c is "AACT" or "SACT" or "AACTS" or "AACT2" or "SACTS") || (dossier.Physique || l.Codes.Any(c => c is "MLGE" or "TETS" or "TEPMH")) && l.Activite.Length > 0) changeActivite["ActiviteDeclaree"] = l.Activite;
            // « La même activité que la société » : une case de l'agent. Sans réponse, elle reste cochée si elle l'était et que les deux activités sont égales (6989879 oui, 7028266 et 6916103 non).
            if (vise.Type is "EPM" or "APA" && changeActivite.Count > 0 && colonnes.Contains("EstActiviteIdentique"))
                remplace["EstActiviteIdentique"] = l.MemeActiviteDite ?? Coche(Lu(await ValeurEtablissementAsync(geste, vise.Id, "EstActiviteIdentique", ct)).ToLowerInvariant()) && l.Activite == await ActiviteAsync(geste, await ActiviteDossierAsync(geste, dossier.Id, ct), ct);
            else if (l.MemeActiviteDite is { } laMeme) remplace = Present(colonnes, new Dictionary<string, object?>(remplace) { ["EstActiviteIdentique"] = laMeme });
            // Le fonds annoncé apporte le début de son activité à l'établissement qui l'achète (9 achats annoncés sur 9 depuis 2025 ; 6809899, 6665208, 6942771).
            if (l.Annonce?.IdActivite is { } sonActivite && l.Codes.Any(ChangeDeFonds) && (await ActiviteAnnonceeAsync(geste, sonActivite, ct)).Debut is { } commencee) changeActivite["DateDebut"] = commencee;
            if (l.Ambulante is { } ambulante) changeActivite["EstAmbulante"] = ambulante;
            if (l.Naf.Length > 0) changeActivite["CodeNaf"] = l.Naf == Retiree ? null : l.Naf;
            if (l.Nature.Length > 0) changeActivite["NatureActivite"] = l.Nature == Retiree ? null : l.Nature;
            // L'etablissement que cette modification vient de creer (le siege transfere dans le meme geste) se corrige sur place.
            if (vise.IdAction == idAction)
            {
                await MettreAJourAsync(geste, "rcs.Etablissement", "Id", vise.Id, Present(colonnes, remplace), ct);
                await ChangerNomDomaineAsync(geste, dossier.Id, null, vise.Id, l.NomDomaine, ct);
                if (vise.IdActivite is { } sienne)
                    await MettreAJourAsync(geste, "rcs.Activite", "Id", sienne, changeActivite, ct);
                foreach (var code in l.Codes.Where(c => OrigineDe(c) is not null || c == "RALG" && s.CodeFonds == c)) await PoserFondsAsync(geste, dossier, idAction, s, l, code, vise.Id, vise.Type, effet, ct);
                continue;
            }
            // Une rue renommee l'est aussi pour le siege quand il est a la meme adresse que le principal, et l'inverse.
            var ensemble = l.Codes.Contains("RUE") ? actifs.Where(e => e.Id == vise.Id || (e.IdAdresse == vise.IdAdresse && e.Type is "SPM" or "EPM" && vise.Type is "SPM" or "EPM" && e.IdAdresse == vise.IdAdresse)).ToList() : [vise];
            // Le principal transfere la ou la societe a deja un secondaire (son NIC est saisi) prend sa place : ce secondaire est supprime (6982274).
            var absorbe = l.Codes.Any(c => c is "TETS" or "TSPP" or "TEPPM" or "TEPMH") && l.Nic.Length > 0 ? actifs.FirstOrDefault(e => e.Id != vise.Id && !EstSiege(e.Type) && !EstPrincipal(e.Type) && e.Nic == l.Nic) : null;
            // Un secondaire qui devient le principal perd la nature déclarée de son activité (2 TEPPM sur 2 qui en avaient une depuis 2025 : 6509388, 6927695).
            if (absorbe is not null) foreach (var nom in new[] { absorbe.Nic, absorbe.Voie }) remplaces[nom] = absorbe;
            if (absorbe is not null && l.Codes.Contains("TEPPM")) changeActivite.TryAdd("NatureActivite", null);
            foreach (var e in ensemble)
            {
                var garde = EstSiege(e.Type) || EstPrincipal(e.Type) ? 1 : await ValeurEtablissementAsync(geste, e.Id, "Ordre", ct) ?? await RangOuvertAsync(geste, dossier.Id, ct);
                await FermerEtablissementAsync(geste, dossier.Id, e.Id, e.Type, idAction, transfere ? "T" : l.Codes.Contains("MLGE") ? "L" : "M", !transfere ? l.Codes.Contains("MLGE") ? l.Devenir == "MGM" ? "MGM" : EstPrincipal(e.Type) ? "LGP" : "LGT" : null : absorbe is null || l.DevenirDit ? l.Devenir : "SI", ct, e.Id == vise.Id ? l : null);
                if (absorbe is not null) await FermerEtablissementAsync(geste, dossier.Id, absorbe.Id, absorbe.Type, idAction, "S", null, ct);
                var rang = Present(colonnes, new Dictionary<string, object?> { ["TypeAdresse"] = e.Type, ["Ordre"] = garde });
                foreach (var (cle, valeur) in remplace) if (e.Id == vise.Id || cle is "IdAdresse" or "IdActionOuverture") rang[cle] = valeur;
                var recree = await RecreerEtablissementAsync(geste, absorbe?.Id ?? e.Id, absorbe?.IdActivite ?? e.IdActivite, inpi, dossier.NonCommerciale, e.Id == vise.Id ? changeActivite : [], rang, ct, transfere);
                if (e.Id == vise.Id) recopies[l.Designation.Trim()] = recree;
                if (e.Id == vise.Id) await ChangerNomDomaineAsync(geste, dossier.Id, absorbe?.Id ?? e.Id, recree, l.NomDomaine, ct);
                if (e.Id == vise.Id) foreach (var code in l.Codes.Where(c => OrigineDe(c) is not null || c == "RALG" && s.CodeFonds == c)) await PoserFondsAsync(geste, dossier, idAction, s, l, code, recree, e.Type, effet, ct);
                if (e.Id == vise.Id && l.Codes.Any(Loue)) await PoserLocataireAsync(geste, dossier, s, l, recree, ct);
                // Le principal transféré dont l'ancien lieu reste ouvert, secondaire de la société (3 TETS sur 32 depuis le 01/09/2025 ; 6839065), comme pour un siège transféré.
                if (transfere && EstPrincipal(e.Type) && l.Devenir == "SEC")
                    await RecreerEtablissementAsync(geste, e.Id, e.IdActivite, inpi, dossier.NonCommerciale, [], Present(colonnes, new Dictionary<string, object?>
                    {
                        ["TypeAdresse"] = "EC", ["IdActionOuverture"] = idAction, ["Ordre"] = await RangOuvertAsync(geste, dossier.Id, ct), ["Etat"] = "C", ["Categorie"] = "ES", ["EstCommercial"] = !dossier.NonCommerciale,
                    }), ct);
            }
        }
    }

    /// <summary>L'objet social a change : les etablissements ouverts dont l'activite n'est plus celle de la societe perdent « activité identique » (ULT_9V_AC_IDEM.cls:32-35, fiche 10231).</summary>
    private static async Task RelireActiviteIdentiqueAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct)).Contains("EstActiviteIdentique")) return;
        await geste.EcrireAsync($"""
            UPDATE rcs.Etablissement SET EstActiviteIdentique = 0 WHERE IdDossier = @d AND EstSupprime = 0 AND EstActiviteIdentique = 1
              AND EXISTS (SELECT 1 FROM rcs.Activite AS sienne JOIN rcs.Activite AS objet ON objet.IdDossier = @d AND objet.Niveau = N'{EtablissementsRcs.Inscrit}'
                          WHERE sienne.IdEtablissement = rcs.Etablissement.Id AND sienne.ActiviteDeclaree <> objet.ActiviteDeclaree)
            """, ct, new SqlParameter("@d", dossier));
    }

    /// <summary>Le rang suivant des etablissements ouverts du dossier (le principal 1, les secondaires 2, 3...), sans les non qualifies (NQ : 6873567).</summary>
    private static async Task<int> RangOuvertAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.Etablissement", "Ordre", ct)) return 2;
        await using var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 1) + 1 FROM rcs.Etablissement WHERE IdDossier = @d AND Ordre < 100000 AND ISNULL(EstSupprime, 0) = 0 AND TypeAdresse <> 'NQ'", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 2;
    }

    /// <summary>La forme, l'objet, le sigle, l'exercice, la duree, l'associe unique, la transmission du patrimoine, la mention d'office rapportee : l'inscrit PM, l'activite du dossier,
    /// son premier exercice et son etat ; puis les adresses confidentielles, une fois les dirigeants ecrits.</summary>
    private static async Task EcrireSocieteAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, IReadOnlyCollection<string> codes, DateTime effet, DateTime effetOccultation, DateTime jour, bool inpi, CancellationToken ct)
    {
        // Ce que la société déclare au registre. Null : le dossier n'a pas d'inscrit personne morale.
        (string Forme, string Sigle, string Cloture)? inscrit = null;
        await using (var r = await geste.LireAsync("SELECT FormeJuridique, Sigle, ClotureStatutaire FROM rcs.InscritMoral WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier.Id)))
            if (await r.ReadAsync(ct)) inscrit = (FormeLigne.Texte(r, "FormeJuridique").Trim(), FormeLigne.Texte(r, "Sigle").Trim(), FormeLigne.Texte(r, "ClotureStatutaire").Trim());
        var (valeurs, declare) = (new Dictionary<string, object?>(), new Dictionary<string, object?>());
        if (s.Forme.Length > 0)
        {
            // L'ancienne forme reste sur l'identité d'avant (PersonnesRcs) : pas de colonne « seconde forme ».
            var ancienne = inscrit?.Forme ?? "";
            declare["FormeJuridique"] = s.Forme;
            foreach (var code in new[] { "FORM", "GAEAR" }) { s.Jeton(code, "[FORM_JURI_ANC]", await DeveloppeAsync(geste, "ref.FormeJuridique", ancienne, ct)); s.Jeton(code, "[FORM_JURI]", await DeveloppeAsync(geste, "ref.FormeJuridique", s.Forme, ct)); }
        }
        if (s.Sigle.Length > 0)
        {
            var ancien = inscrit?.Sigle ?? "";
            var nouveau = s.Sigle == Retiree ? "" : s.Sigle;
            (declare["Sigle"], valeurs["AncienSigle"]) = (NulSiVide(nouveau), NulSiVide(ancien));
            s.Jeton("SIGL", "[SIGLE_ANC]", ancien); s.Jeton("SIGL", "[SIGLE]", nouveau);
        }
        if (s.Cloture.Length > 0)
        {
            static string EnLettres(string jjmm) => DateTime.TryParseExact(jjmm + "2024", "ddMMyyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd MMMM", CultureInfo.GetCultureInfo("fr-FR")) : "";
            s.Jeton("EXER", "[DATE_EXER_ANC]", EnLettres(inscrit?.Cloture ?? "")); s.Jeton("EXER", "[DATE_EXER]", EnLettres(s.Cloture));
            valeurs["ClotureStatutaire"] = s.Cloture;
        }
        if (s.Expiration is { } expiration) { valeurs["DateExpiration"] = expiration; s.Jeton("DURE", "[DATE_EXPIRATION]", $"{expiration:dd/MM/yyyy}"); }
        if (codes.Contains("RLUNI")) valeurs["EstAssocieUnique"] = true;
        if (codes.Contains("UNIRL")) valeurs["EstAssocieUnique"] = false;
        if (s.Tupa is { } t)
        {
            (valeurs["DateDissolution"], valeurs["DateFormaliteDissolution"], valeurs["JournalAnnonces"], valeurs["DateAnnonceDissolution"]) = (effet, jour, t.Journal, t.Parution);
            var adresse = await AdresseAsync(geste, t.Adresse.Numero, t.Adresse.TypeVoie, t.Adresse.Voie, t.Adresse.Complement, t.Adresse.CodePostal, t.Adresse.Commune, ct);
            var associe = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale,
                new Dictionary<string, object?> { ["Civilite"] = "PM", ["Denomination"] = t.Denomination, ["FormeJuridique"] = t.Forme, ["SirenDeclare"] = t.Siren }, ct, entreprise: false);
            await geste.InsererAsync("rcs.Entourage", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdIdentite"] = associe, ["IdAdresse"] = adresse, ["Role"] = "ASU", ["Ordre"] = 1, ["DateRole"] = t.Depuis ?? effet, ["SensDateRole"] = "R",
                ["CodeGreffe"] = t.Greffe, ["NumeroGestion"] = t.Gestion, ["EstNonInscrit"] = false, ["ModificationCfe"] = "N", ["EstSupprime"] = false,
            }, ct);
            var siren = t.Siren is { Length: 9 } n ? $", {n[..3]} {n[3..6]} {n[6..]}" : "";
            var greffe = "";
            if (t.Greffe is { } g && await DemandeClotureeV2.ColonneAsync(geste, "ref.Greffe", "Libelle", ct))
                await using (var r = await geste.LireAsync("SELECT Libelle FROM ref.Greffe WHERE Code = @c", ct, new SqlParameter("@c", g)))
                    greffe = await r.ReadAsync(ct) ? $" RCS {FormeLigne.Texte(r, "Libelle").Trim()}" : "";
            s.Jeton("TUPA", "[ACTIONNAIRE/ASSOCIE]", $"l'associé unique {t.Denomination} {await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, adresse, ct)}{siren}{greffe}");
            s.Jeton("TUPA", "[JAL_DISSOLUTION]", await JournalEcritAsync(geste, t.Journal, t.Parution, ct));
            await geste.EcrireAsync("UPDATE rcs.Dossier SET EtatDossier = '3' WHERE Id = @d", ct, new SqlParameter("@d", dossier.Id));
        }
        if (inscrit is not null)
        {
            if (declare.Count > 0) await PersonnesRcs.ChangerInscritAsync(geste, dossier.Id, declare, declare, ct);
            await MettreAJourAsync(geste, "rcs.DossierMorale", "IdDossier", dossier.Id, valeurs, ct);
        }

        // L'objet social : l'activite de l'INSCRIT, modifiee sur place.
        if (s.Objet.Length > 0)
        {
            var sienne = await ActiviteDossierAsync(geste, dossier.Id, ct);
            s.Jeton("MACTM", "[ACT_PRI_ANC]", await ActiviteAsync(geste, sienne, ct) ?? ""); s.Jeton("MACTM", "[ACT_PRI]", s.Objet);
            var objet = new Dictionary<string, object?> { ["ActiviteDeclaree"] = s.Objet };
            if (sienne is { } a) await MettreAJourAsync(geste, "rcs.Activite", "Id", a, objet, ct);
            else await EtablissementsRcs.AjouterActiviteAsync(geste, dossier.Id, null, objet, ct);
        }

        // PEXE : le premier exercice, sa cloture prorogee ; l'assemblee six mois apres, le depot un mois plus tard, deux par l'INPI (exercice 631740 de RIG_DEV).
        if (s.PremierExercice is { } cloture && await DemandeClotureeV2.TableAsync(geste, "rcs.Exercice", ct))
        {
            static DateTime FinDeMois(DateTime d, int mois) => new DateTime(d.Year, d.Month, 1).AddMonths(mois + 1).AddDays(-1);
            await geste.EcrireAsync("""
                UPDATE rcs.Exercice SET DateCloture = @c, EstClotureDerogatoire = 1, DateLimiteAssemblee = @a, DateLimiteDepot = @l
                WHERE Id = (SELECT TOP (1) Id FROM rcs.Exercice WHERE IdDossier = @d ORDER BY DateCloture, Id)
                """, ct, new SqlParameter("@c", cloture), new SqlParameter("@a", FinDeMois(cloture, 6)), new SqlParameter("@l", FinDeMois(cloture, inpi ? 8 : 7)), new SqlParameter("@d", dossier.Id));
        }

        // La mention d'office rapportee (MORCA la cessation, MORAP la radiation) et la reprise d'activite (REPAC) : le dossier redevient actif, son principal ferme rouvre.
        if (codes.Contains("MORCE"))
            // La radiation d'office rapportée (R123-130) : le dossier revient à ce qu'il était, en sommeil si son activité avait cessé (547428 : état 2).
            await geste.EcrireAsync("UPDATE rcs.Dossier SET DateRadiation = NULL, EtatDossier = CASE WHEN DateCessation IS NULL THEN '1' ELSE '2' END WHERE Id = @d", ct, new SqlParameter("@d", dossier.Id));
        if (codes.FirstOrDefault(c => c is "MORCA" or "MORAP" or "REPAC" or "RACT" || RapportsOfficeRecents.Contains(c)) is { } reprise)
        {
            // MOSNR rapporte la seule mention d'office (MOREG : état 2 et cessation) ; les autres, une radiation : l'activité cessée avant elle le reste, comme pour MORCE.
            var radiation = reprise != "MOSNR" && RapportsOfficeRecents.Contains(reprise);
            await geste.EcrireAsync(radiation ? "UPDATE rcs.Dossier SET DateRadiation = NULL, EtatDossier = CASE WHEN DateCessation IS NULL THEN '1' ELSE '2' END WHERE Id = @d"
                : $"UPDATE rcs.Dossier SET EtatDossier = '1', DateCessation = NULL, DateFormaliteCessation = NULL{(reprise == "MORAP" ? ", DateRadiation = NULL" : "")} WHERE Id = @d", ct, new SqlParameter("@d", dossier.Id));
            radiation |= reprise == "MORAP";
            if (dossier.Physique) { if (radiation || reprise is "MORCA" or "MOSNR") await RouvrirCommercantAsync(geste, dossier.Id, radiation ? null : idAction, ct); }
            else if ((await ActifsAsync(geste, dossier.Id, ct)).All(e => e.Type != "EPM"))
            {
                (int Id, int? Activite)? dernier = null;
                await using (var r = await geste.LireAsync($"SELECT TOP (1) e.Id, {Import.Etablissements.ActiviteDe("e")} FROM rcs.Etablissement AS e WHERE e.IdDossier = @d AND e.TypeAdresse = 'AEPM' ORDER BY e.Id DESC", ct, new SqlParameter("@d", dossier.Id)))
                    if (await r.ReadAsync(ct)) dernier = (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1));
                if (dernier is { } f)
                    await RecreerEtablissementAsync(geste, f.Id, f.Activite, inpi, dossier.NonCommerciale, [], Present(await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct),
                        new Dictionary<string, object?> { ["TypeAdresse"] = "EPM", ["Ordre"] = 1, ["IdActionOuverture"] = idAction, ["Etat"] = reprise == "REPAC" ? "R" : "O", ["EstDejaConnu"] = true,
                            ["ModeExploitation"] = NulSiVide(Lu(await ValeurEtablissementAsync(geste, f.Id, "ModeExploitation", ct))) ?? "D",
                            // Sa catégorie jamais dite devient « SEP » (10 fois sur 10 depuis 2025 : 6855589, 6938487, 6905825).
                            ["Categorie"] = NulSiVide(Lu(await ValeurEtablissementAsync(geste, f.Id, "Categorie", ct))) ?? "SEP" }), ct);
            }
        }

        // OCDOM : l'adresse confidentielle du dirigeant, y compris celui qui vient d'arriver ; il n'est « M » que si rien d'autre ne le change.
        if (s.Occultes.Count > 0)
        {
            var texte = "";
            var nouvelles = new HashSet<int>();
            await using (var r = await geste.LireAsync("SELECT Id FROM rcs.Dirigeant WHERE IdDossier = @d AND IdAction = @a AND ModificationCfe = 'Z'", ct, new SqlParameter("@d", dossier.Id), new SqlParameter("@a", idAction)))
                while (await r.ReadAsync(ct)) nouvelles.Add(r.GetInt32(0));
            foreach (var o in s.Occultes.Where(o => o.Representant.Length > 0)) texte += await OcculterRepresentantAsync(geste, dossier.Id, idAction, o.Fonction, o.Nom, o.Representant, ct);
            foreach (var (fonction, nom, prenoms, _) in s.Occultes.Where(o => o.Representant.Length == 0))
                foreach (var d in (await DirigeantsAsync(geste, dossier.Id, fonction, nom, ct)).Where(d => prenoms.Length == 0 || string.Equals(d.Prenoms, prenoms, StringComparison.OrdinalIgnoreCase)))
                {
                    await geste.EcrireAsync("""
                        UPDATE rcs.Dirigeant SET EstAdresseOccultee = 1, ModificationCfe = CASE WHEN IdAction = @a THEN ModificationCfe ELSE 'M' END,
                               DateEffetModification = CASE WHEN IdAction = @a THEN DateEffetModification ELSE @e END, IdAction = @a WHERE Id = @i
                        """, ct, new SqlParameter("@a", idAction), new SqlParameter("@e", effetOccultation), new SqlParameter("@i", d.Id));
                    // Celui qui change de fonction dans la meme modification a deux lignes au dossier, l'ancienne et la nouvelle : RIG v2 l'ecrit deux fois (6960744).
                    var fois = nouvelles.Contains(d.Id) ? 2 : 1;
                    texte += string.Concat(Enumerable.Repeat($"\r\nOccultation de l'adresse du dirigeant {EcrivainImmatriculation.NomOccultation(d.Patronyme, d.Prenoms, d.NomUsage)}", fois));
                }
            s.Jeton("OCDOM", "[TEXTE_OCCULTATION]", texte);
        }
        if (s.Conjoints.Count > 0) await EcrireConjointsAsync(geste, s, idAction, effet, ct);
    }

    internal const string ChampConjoints = "Conjoint d'un dirigeant", ColonneConjointEst = "Son conjoint est", ColonneConjointCivilite = "Conjoint — civilité", ColonneConjointNom = "Conjoint — nom",
                          ColonneConjointPrenoms = "Conjoint — prénoms", ColonneConjointNaissance = "Conjoint — date de naissance", ColonneConjointLieu = "Conjoint — lieu de naissance";

    /// <summary>TYPE_CONJOINT de RIG v2 ; « retiré » l'efface.</summary>
    internal static readonly (string Dit, string Code)[] TypesConjoint = [("collaborateur", "1"), ("associé", "2"), ("salarié", "3"), ("retiré", "")];

    private sealed record ConjointDeclare(DirigeantInscrit Dirigeant, string Type, string Civilite, string Nom, string Prenoms, DateTime? Naissance, string? Lieu);

    /// <summary>COLPM, le conjoint qui travaille avec un dirigeant (18 modifications depuis 2024) : DIRIGEANT_PP.TYPE_CONJOINT et son nom (SITUATION_MATRIMO), le dirigeant « M », et la phrase de TexteCOLDirigeant
    /// (ULT_CMPMNTOBS.cls:2000-2100) : ajout, modification ou suppression selon ce que le dossier portait.</summary>
    private static async Task EcrireConjointsAsync(GesteEnCours geste, Societe s, int idAction, DateTime effet, CancellationToken ct)
    {
        var phrases = new List<string>();
        foreach (var c in s.Conjoints)
        {
            string avant = "", ancien = "";
            int? situation = null, adresse = null;
            await using (var r = await geste.LireAsync("""
                SELECT ISNULL(RTRIM(g.TypeConjoint), ''), g.IdSituationMatrimoniale, g.IdAdresse, ISNULL(RTRIM(n.Civilite), ''), ISNULL(RTRIM(n.Prenoms), ''), ISNULL(RTRIM(n.Patronyme), '')
                FROM rcs.Dirigeant AS g LEFT JOIN rcs.SituationNommee AS n ON n.Id = g.IdSituationMatrimoniale WHERE g.Id = @i
                """, ct, new SqlParameter("@i", c.Dirigeant.Id)))
                if (await r.ReadAsync(ct)) (avant, situation, adresse, ancien) = (r.GetString(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2), $"{r.GetString(3)}|{r.GetString(4)}|{r.GetString(5)}");
            var tenu = ancien.Length > 2 ? ancien.Split('|') : ["", "", ""];
            var precedent = $"{(tenu[0].Length > 0 ? await DeveloppeAsync(geste, "ref.Civilite", tenu[0], ct) : "")} {tenu[1]} {tenu[2]}";
            var nouveau = $"{(c.Type.Length > 0 ? await DeveloppeAsync(geste, "ref.Civilite", c.Civilite, ct) : "")} {c.Prenoms} {c.Nom}";
            var de = $"du conjoint collaborateur de : {(c.Dirigeant.Civilite is { Length: > 0 } civilite ? await DeveloppeAsync(geste, "ref.Civilite", civilite, ct) : "")} {c.Dirigeant.PrenomUsage ?? c.Dirigeant.Prenoms} {c.Dirigeant.Patronyme}";
            phrases.Add(c.Type.Length == 0 ? $"Suppression {de}\r\nAncien conjoint collaborateur : {precedent}"
                : avant.Length > 0 ? $"Modification {de}\r\nAncienne valeur : {precedent}\r\nNouvelle valeur : {nouveau}" : $"Ajout {de}\r\nConjoint collaborateur : {nouveau}");
            if (c.Type.Length > 0)
            {
                var valeurs = new Dictionary<string, object?> { ["Civilite"] = c.Civilite, ["Patronyme"] = c.Nom, ["Prenoms"] = c.Prenoms, ["DateNaissance"] = c.Naissance, ["LieuNaissance"] = c.Lieu, ["IdAdresse"] = adresse };
                // Une situation partagee, ou celle du conjoint d'avant, garde son nom : le nouveau a la sienne.
                situation = await PersonnesRcs.AjouterRoleAsync(geste, "rcs.SituationNommee", valeurs, ct);
            }
            await geste.EcrireAsync("""
                UPDATE rcs.Dirigeant SET TypeConjoint = @t, IdSituationMatrimoniale = @m, ModificationCfe = CASE WHEN IdAction = @a THEN ModificationCfe ELSE 'M' END,
                       DateEffetModification = CASE WHEN IdAction = @a THEN DateEffetModification ELSE @e END, IdAction = @a WHERE Id = @i
                """, ct, new SqlParameter("@t", c.Type.Length > 0 ? c.Type : DBNull.Value), new SqlParameter("@m", (object?)situation ?? DBNull.Value), new SqlParameter("@a", idAction), new SqlParameter("@e", effet), new SqlParameter("@i", c.Dirigeant.Id));
        }
        s.Jeton("COLPM", "[CONJOINT_DIRIGEANT]", string.Join("\r\n", phrases.Distinct()));
    }

    /// <summary>La phrase du descriptif BODACC d'un evenement de ce fichier ; null s'il n'est pas publie (DescriptifBodacc, ULT_GERBODIMR.cls:605).</summary>
    private static string? Descriptif(string code, Societe s) => code switch
    {
        "FORM" => "Modification de la forme juridique.", "SIGL" => "Modification du sigle.", "TSSM" => "Nouveau siège.", "DACR" => "Mise en activité de la société.",
        "AACT" or "SACT" when s.Etablissements.Any(l => l.Codes.Contains(code) && l.Designation.Trim().ToLowerInvariant() is "" or "principal") => "Modification de l'activité.",
        "MDDA" => "Modification de la date de début d'activité.", "REPAC" or "RACT" => "Reprise de l'activité après suspension.", "TSPP" => "Nouvel établissement principal.", "CTEM" => "Cessation d'activité avec maintien de l'immatriculation au RCS.",
        "NUSA" => s.NomUsageRetire ? "Suppression du nom d'usage." : "Modification du nom d'usage.", "NOPA" => "Modification du nom patronymique.",
        "NOCOP" or "SNCOP" => s.Etablissements.FirstOrDefault(l => l.Codes.Contains(code))?.PhraseNomCommercial,
        "TUPA" => "Dissolution sans liquidation de la société, décision de l'associé unique. Les créanciers peuvent faire opposition dans les 30 jours du présent avis.",
        _ => DescriptifFonds(code, s),
    };
}
