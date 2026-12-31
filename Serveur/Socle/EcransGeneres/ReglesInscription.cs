using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Un acte d'endettement qu'un type admet a l'inscription (rcs.ActeParTypeSurete, rcs.TypeActeSurete).</summary>
public sealed record ActeAdmis(string Code, string Libelle, bool DateObligatoire, bool AuteurObligatoire);

/// <summary>Un type d'inscription, ses reglages valables a une date (le sien, sinon le defaut, sinon sa valeur d'origine sur le type) et ses actes.</summary>
public sealed record TypeRegle(string Code, string Libelle, IReadOnlyDictionary<string, string> Reglages, IReadOnlyList<ActeAdmis> Actes);

/// <summary>
/// CE QUE LE TYPE D'INSCRIPTION MONTRE ET EXIGE (plan-502d009e, lot 1, 30/12/2026). Une seule regle : la page la recoit (ChoixEcran.Regles) et l'ecrivain la controle (ReglesDeSaisie).
/// SOURCE : OPEG_INSCRIPTION._InitVisibility et INSCRIPTION_PARAMETRE, importee dans rcs.ReglageSurete (type vide = defaut, surcharge par type). Etat* : 0 non visible, 1 visible obligatoire,
/// 2 visible facultatif, 3 et 4 de meme avec plusieurs lignes (eTypeAffichage, Inscription.parametre.cs:503-530).
/// UN REGLAGE ABSENT DE LA BASE garde le comportement d'avant : le warrant, l'acteur et l'acte masques, le reste offert, le creancier exige.
/// AJOUTER UN CHAMP de l'ecran : une ligne dans <see cref="Regle"/>, a sa cle « Étape › Champ », et l'oter de la liste des ecarts de tests/EcransGeneresCheck/ReglesParType.cs.
/// </summary>
public static class ReglesInscription
{
    /// <summary>Les listes de codes de l'endettement (ChoixEcran.Listes). « actes » et « motifsRadiation » suivies d'une espace et du type : ceux que ce type admet.</summary>
    public const string TypesInscription = "typesInscription", Actes = "actes", TypesMention = "typesMention", MotifsRadiation = "motifsRadiation", TypesEtat = "typesEtat",
                          Formes = "formes", Greffes = "greffes", Civilites = "civilites", Monnaies = "monnaies", TypesBien = "typesBien", CategoriesBien = "categoriesBien",
                          Voies = "voies", MotifsReclamation = "motifsReclamation", MotifsRsm = "motifsRsm", ModesPaiement = "modesPaiement", MotifsDecision = "motifsDecision";

    /// <summary>Les civilites d'une personne physique ; PM, ou rien, designe une societe.</summary>
    private static readonly string[] CivilitesPhysiques = ["MR", "MME", "MLLE", "ME"];

    /// <summary>Les types d'inscription qui admettent chaque type de mention (TYPE_MMA et sa table de compatibilite, relevees dans RIG_DEV le 30/12/2026 ; rcs.TypeMentionSurete ne la porte pas) :
    /// la liste « typesMention &lt;type&gt; » n'offre que ceux-la. Un type de mention que le greffe a ajoute (absent d'ici) reste offert partout. L'ecrivain ne le refuse pas : RIG v2 filtre sa liste, sans controle.</summary>
    private static readonly Dictionary<string, string> TypesDeLaMention = new(StringComparer.Ordinal)
    {
        ["ACRE1"] = "V", ["ACRE2"] = "V", ["ADR"] = "K", ["ALI"] = "G;NP", ["CHFOR"] = "V;N;A;B;O", ["CHLOC"] = "L;C;R", ["CONP"] = "S;T", ["CONS"] = "S;T", ["CONT"] = "S;T",
        ["DENOC"] = Ordinaires, ["DENOD"] = Ordinaires, ["NOMJF"] = Ordinaires, ["DIM"] = "K", ["DOM"] = "K", ["ELDO"] = "V;N;A;B;O", ["FORM"] = "V;N;A;B;O", ["GAG"] = "G;K;NP", ["LIVR"] = "O",
        ["MENTI"] = "A;C;D;E;H;L;N;O;P;R;V;W;Y;I;J;X;F;K;G;Z;B;Q;NP;WA", ["NJD"] = "N;Y;J;Z", ["NJP"] = "N;Y;J", ["NJP9"] = "N;Y;J", ["NJPSC"] = "Y;Z", ["NOD"] = "O", ["NOD2"] = "O", ["NPAR"] = "Y",
        ["OBS"] = "M", ["PARI1"] = "V;N;A;B;O;G;NP", ["PARI2"] = "V;N;A;B;O;G;NP", ["PREN"] = "V;N;A;B;O", ["PRIM1"] = "V;N;A;B", ["PRIM2"] = "V;N;A;B", ["RANG1"] = "V;N;A;B", ["RANG2"] = "V;N;A;B",
        ["RAR"] = "V", ["RCS"] = "V;N;A;B", ["REN1"] = "V;N;A;B", ["REN2"] = "V;N;A;B;O", ["RPAM"] = "V;N;A;B;O", ["RPAS"] = Ordinaires + ";S;T", ["SUBD1"] = Ordinaires + ";S;T",
        ["SUBD2"] = Ordinaires + ";S;T", ["TRS"] = Ordinaires + ";S;T", ["SERI"] = "O;C;R;L", ["SIS"] = "O", ["SUB1"] = "V;N;A;B;O", ["SUB2"] = "V;N;A;B;O", ["SUB3"] = "V;N;A;B;O",
        ["TRCB"] = "C;L;R", ["TRF"] = "V;N;A;B", ["TRM"] = "O", ["TRSF"] = "V;N;A;B",
    };
    private const string Ordinaires = "A;B;C;D;E;H;I;J;L;N;O;P;R;V;W;Y;X;F;Q;WA";

    private const string SelonLocataire = "Locataire avec avis au propriétaire";

    private static string Cle(string etape, string champ) => GesteEcran.Cle(etape, champ);

    /// <summary>La regle d'un type.</summary>
    public static RegleDeSaisie Regle(TypeRegle type)
    {
        const string masque = RegleDeChamp.Masque, facultatif = RegleDeChamp.Facultatif, obligatoire = RegleDeChamp.Obligatoire;
        string? R(string nom) => type.Reglages.GetValueOrDefault(nom);
        string Etat(string nom, string absent = facultatif) => R(nom) switch { null => absent, "1" or "3" => obligatoire, "2" or "4" => facultatif, _ => masque };
        bool Multiple(string nom) => R(nom) is "3" or "4";
        string Gere(string nom) => R(nom) is null or "1" ? facultatif : masque;
        var champs = new Dictionary<string, RegleDeChamp>(StringComparer.Ordinal);
        var multiples = new List<string> { Debiteur };
        void Dit(string cle, string etat) => champs[cle] = new RegleDeChamp(etat);

        Dit(Debiteur, obligatoire);
        Dit(EcrivainInscriptionsEndettement.Inscription, obligatoire);
        Dit(Cle(Debiteur, ChampMatricule), Etat("EtatDebEndMatriculeEmplo", masque));
        Dit(Cle(EcrivainInscriptionsEndettement.Inscription, ChampDateEffet), Etat("EtatDateEffet"));
        // Le type est saisi quand sa regle sert : l'etape n'est donc jamais vide.
        Dit(Cle(EcrivainInscriptionsEndettement.Inscription, ChampType), obligatoire);
        // Seul le Tresor renouvelle ici une autre inscription (OPEG_DEBITEUR.cs:400-411).
        Dit(Cle(EcrivainInscriptionsEndettement.Inscription, ChampRenouvelee), type.Code == TypeTresor ? facultatif : masque);

        Dit(Creancier, Etat("EtatCreancier", obligatoire));
        Dit(Cle(Creancier, ChampNom), obligatoire);
        Dit(Cle(Creancier, ChampForme), facultatif);
        Dit(Cle(Creancier, ChampSirenCreancier), facultatif);
        Dit(Cle(Creancier, ChampVilleRcs), facultatif);
        Dit(Cle(Creancier, ChampAdresse), R("IsObliCreancierAdresse") == "1" ? obligatoire : facultatif);
        var avecAdresse = new ConditionDeSaisie(Cle(Creancier, ChampAdresse));
        champs[Cle(Creancier, ChampCodePostal)] = new(facultatif) { ExigeSi = avecAdresse };
        champs[Cle(Creancier, ChampVille)] = new(facultatif) { ExigeSi = avecAdresse };
        var domicile = Etat("EtatDomicileElu");
        Dit(Cle(Creancier, ChampDomicile), domicile);
        foreach (var champ in new[] { ChampAdresseDomicile, ChampCodePostalDomicile, ChampVilleDomicile }) Dit(Cle(Creancier, champ), domicile == masque ? masque : facultatif);
        var creancierPhysique = new ConditionDeSaisie(Cle(Creancier, ChampCiviliteCreancier), CivilitesPhysiques);
        foreach (var champ in new[] { ChampPrenomsCreancier, ChampNomUsageCreancier }) champs[Cle(Creancier, champ)] = new(facultatif) { MontreSi = creancierPhysique };
        Dit(SectionAutresCreanciers, R("EtatCreancier") is null || Multiple("EtatCreancier") ? facultatif : masque);
        Dit(Cle(SectionAutresCreanciers, ChampAutresCreanciers), facultatif);
        if (Multiple("EtatCreancier")) multiples.Add(Creancier);

        // La creance entiere est exigee comme son montant (OPE_CREANCE_ENDETTEMENT.cs:44-76, FT 17549). L'expiration et l'exigibilite s'ecrivent dans la meme colonne de RIG v2 (CREED_DATE_EXPIRATION).
        var montant = R("IsObliCreEndMontant") == "1" ? obligatoire : facultatif;
        Dit(Creance, Etat("EtatCreEnd") == masque ? masque : montant);
        Dit(Cle(Creance, ChampMontant), montant);
        Dit(Cle(Creance, ChampMonnaie), facultatif);
        Dit(Cle(Creance, ChampExpiration), Etat("EtatCreEndDateExpiration"));
        Dit(Cle(Creance, ChampExigibilite), Etat("EtatCreEndDateExigibilite", masque));

        // Le bien d'un nantissement de parts n'est fait que de parts ; un gage en porte ou non (OPEG_BIEN_CONCERNE.cs:95, :166-170).
        var bien = Etat("EtatBienCon");
        var (np, gage) = (type.Code == TypeNantissementParts, type.Code == TypeGage);
        var parts = Cle(SectionParts, ChampParts);
        string[] ouParts = gage ? [parts] : [];
        champs[Bien] = new(np ? masque : bien) { SaufSi = ouParts };
        champs[Cle(Bien, ChampBien)] = new(Etat("EtatBienConDescription")) { SaufSi = ouParts };
        // Les clauses de la creance et la description du bien ; un reglage « Gerer… » a 1 offre le champ sans l'exiger.
        foreach (var c in Complements) Dit(Cle(c.Etape, c.Champ), EtatDuComplement(c, type.Code, n => n.StartsWith("Gerer", StringComparison.Ordinal) ? Gere(n) : Etat(n)));
        // Un prix montre est exige jusqu'a ce qu'un des trois soit saisi (OPE_BIEN_CONCERNE_PRIX).
        string[] prix = [.. new[] { ChampPrixMateriel, ChampPrixMarchandises, ChampPrixIncorporels }.Select(c => Cle(Bien, c))];
        if (Etat("EtatBienConPrix") != masque) foreach (var c in prix) champs[c] = new(R("EtatBienConPrix") is null ? facultatif : obligatoire) { SaufSi = [.. prix.Where(p => p != c)] };
        var adresseBien = Etat("EtatBienConAdresse");
        Dit(Cle(Bien, ChampAdresseBien), adresseBien);
        foreach (var champ in new[] { ChampCodePostalBien, ChampVilleBien }) champs[Cle(Bien, champ)] = new(adresseBien == masque ? masque : facultatif) { ExigeSi = new(Cle(Bien, ChampAdresseBien)) };
        Dit(Cle(Bien, ChampBiensSuivants), R("EtatBienCon") is null || Multiple("EtatBienCon") ? facultatif : masque);
        Dit(SectionParts, np ? bien : gage && bien != masque ? facultatif : masque);
        Dit(parts, np ? bien : facultatif);
        // Le bateau grevé, à la place du bien : un navire (EtatBateau) ou un bateau fluvial (EtatBateauHF) ; seul un navire a un état des inscriptions (EcrivainInscriptionsEndettement.Bateau.cs).
        var navire = Etat("EtatBateau", TypesNavire.Contains(type.Code) ? obligatoire : masque);
        var bateau = navire != masque ? navire : Etat("EtatBateauHF", TypesBateau.Contains(type.Code) && !TypesNavire.Contains(type.Code) ? obligatoire : masque);
        Dit(SectionBateau, bateau);
        Dit(Cle(SectionBateau, ChampBateau), bateau);
        Dit(Cle(SectionBateau, ChampEtatNavire), navire == masque ? masque : facultatif);
        if (Multiple("EtatBienCon")) multiples.Add(Bien);

        // Un acte exige l'est aussi par un acte suivant, ou par ceux de la formalite reçue (PROC_CINS._DeduireActesRsmDesPieces). La date et l'auteur suivent le code de l'acte.
        var code = Cle(Acte, ChampCodeActe);
        var suivants = Cle(Acte, ChampAutresActes);
        var rsm = Cle(EcrivainInscriptionsEndettement.Inscription, ChampDemandeRsm);
        ConditionDeSaisie? Selon(Func<ActeAdmis, bool> exige) => type.Actes.Where(exige).Select(a => a.Code).ToArray() is { Length: > 0 } codes ? new(code, codes) : null;
        champs[Acte] = new(Etat("EtatActeEnd", masque)) { SaufSi = [rsm] };
        champs[code] = new(obligatoire) { SaufSi = [suivants, rsm], Liste = $"{Actes} {type.Code}" };
        champs[Cle(Acte, ChampDateActe)] = new(facultatif) { ExigeSi = Selon(a => a.DateObligatoire) };
        champs[Cle(Acte, ChampAuteur)] = new(facultatif) { ExigeSi = Selon(a => a.AuteurObligatoire) };
        // Montres a la radiation seulement (OPE_ACTE_ENDETTEMENT.Designer.cs:91-175).
        foreach (var champ in new[] { ChampLocalisation, ChampDateEnregistrement, ChampLieuEnregistrement }) Dit(Cle(Acte, champ), masque);
        Dit(Cle(Acte, ChampReponseImpaye), Etat("EtatActeEndReponseImpaye"));
        Dit(Cle(Acte, ChampDuree), Etat("EtatActeEndDureeValidite"));
        Dit(suivants, Multiple("EtatActeEnd") ? facultatif : masque);
        if (Multiple("EtatActeEnd")) multiples.Add(Acte);

        // Le warrant : l'avis au proprietaire et l'acteur avise vont au locataire avec avis (OPE_WARRANT.cs:83-94), l'inscription initiale au transfert.
        var warrant = Etat("EtatWarrant", masque);
        var locataire = new ConditionDeSaisie(Cle(SectionWarrant, ChampQualiteDebiteur), SelonLocataire);
        var transfert = new ConditionDeSaisie(Cle(SectionWarrant, ChampTransfert), "oui");
        Dit(SectionWarrant, warrant);
        foreach (var champ in new[] { ChampQualiteDebiteur, ChampNumOrdreAvis, ChampDispense, ChampGarde, ChampInterdiction, ChampTransfert }) Dit(Cle(SectionWarrant, champ), facultatif);
        champs[Cle(SectionWarrant, ChampAvisProprietaire)] = new(facultatif) { MontreSi = locataire };
        foreach (var champ in new[] { ChampDateLrarAvis, ChampDateOpposition }) champs[Cle(SectionWarrant, champ)] = new(obligatoire) { MontreSi = locataire };
        foreach (var champ in new[] { ChampNumInitial, ChampDateInitial, ChampLieuInitial }) champs[Cle(SectionWarrant, champ)] = new(facultatif) { MontreSi = transfert };

        var acteur = Etat("EtatActIns", masque);
        champs[SectionActeur] = warrant == masque ? new(acteur) : new(acteur) { MontreSi = locataire, ExigeSi = locataire };
        var personne = Cle(SectionActeur, ChampPersonne);
        var physique = new ConditionDeSaisie(personne, PersonnePhysique);
        Dit(personne, facultatif);
        Dit(Cle(SectionActeur, ChampNomActeur), obligatoire);
        champs[Cle(SectionActeur, ChampFormeActeur)] = new(facultatif) { MontreSi = new(personne, "", "Personne morale") };
        champs[Cle(SectionActeur, ChampCiviliteActeur)] = new(facultatif) { MontreSi = physique };
        champs[Cle(SectionActeur, ChampPrenomsActeur)] = new(obligatoire) { MontreSi = physique };
        champs[Cle(SectionActeur, ChampNomUsageActeur)] = new(facultatif) { MontreSi = physique };
        Dit(Cle(SectionActeur, ChampSirenActeur), Etat("EtatActInsSiren"));
        Dit(Cle(SectionActeur, ChampVilleRcsActeur), Etat("EtatActInsVilleRcs"));
        var adresse = Etat("EtatActInsAdresse");
        Dit(Cle(SectionActeur, ChampAdresseActeur), adresse);
        foreach (var champ in new[] { ChampCodePostalActeur, ChampVilleActeur })
            champs[Cle(SectionActeur, champ)] = new(adresse == masque ? masque : facultatif) { ExigeSi = new(Cle(SectionActeur, ChampAdresseActeur)) };
        Dit(Cle(SectionActeur, ChampNumeroDepot), Etat("EtatActInsNumDepot"));
        Dit(Cle(SectionActeur, ChampDateDepot), Etat("EtatActInsDateDepot"));

        Dit(Cle(SectionMention, ChampNantissementJudiciaire), type.Code == TypeNantissementFonds ? facultatif : masque);

        // Les editions que RIG v2 propose pour ce type (UltCombocheckBoxEditions.cs:78-105).
        var editions = EditionsRcsV2.Etape;
        Dit(Cle(editions, EditionInpi), Gere("GererCertifInpi"));
        Dit(Cle(editions, EditionProvision), Gere("GererDemandeProvision"));
        Dit(Cle(editions, SansCertificatMention), Gere("GererCertifMentionMarge"));
        champs[Cle(editions, SansCertificatTransfert)] = new(warrant == masque ? masque : facultatif) { MontreSi = transfert };

        return new RegleDeSaisie(LecteurRechercheInscriptions.Clair(type.Libelle, type.Code), champs) { Validite = Validite(Nombre("NbAnneeDeValidite"), Nombre("NbMoisDeValidite")), Multiples = [.. multiples] };
        int Nombre(string nom) => int.TryParse(R(nom), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    private static string? Validite(int annees, int mois)
    {
        var a = annees > 0 ? $"{annees} an{(annees > 1 ? "s" : "")}" : "";
        var m = mois > 0 ? $"{mois} mois" : "";
        return a.Length + m.Length == 0 ? null : string.Join(" et ", new[] { a, m }.Where(x => x.Length > 0));
    }

    /// <summary>Les reglages de chaque type a une date : la ligne du type la plus recente, sinon celle du defaut (Inscription.parametre.cs:1564-1590).</summary>
    public static Dictionary<string, string> Reglages(IEnumerable<(string? Type, string Nom, string Valeur, DateTime Activation)> lignes, string type, DateTime date)
        => lignes.Where(l => (l.Type is null || l.Type == type) && l.Activation <= date).GroupBy(l => l.Nom, StringComparer.Ordinal)
                 .ToDictionary(g => g.Key, g => g.OrderBy(l => l.Type is null).ThenByDescending(l => l.Activation).First().Valeur.Trim(), StringComparer.Ordinal);

    /// <summary>Tous les types de la base du greffe avec leurs reglages a <paramref name="date"/> ; <paramref name="code"/> : celui-la seul.</summary>
    internal static async Task<List<TypeRegle>> TypesAsync(SqlConnection cn, SqlTransaction? tx, DateTime date, string? code, CancellationToken ct)
    {
        async Task<List<T>> Lire<T>(string sql, Func<SqlDataReader, T> ligne)
        {
            await using var cmd = new SqlCommand(sql, cn, tx);
            cmd.Parameters.AddWithValue("@t", (object?)code ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var lus = new List<T>();
            while (await r.ReadAsync(ct)) lus.Add(ligne(r));
            return lus;
        }
        string T(SqlDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();
        var reglages = await Lire("SELECT TypeSurete, Nom, Valeur, DateActivation FROM rcs.ReglageSurete WHERE @t IS NULL OR TypeSurete IS NULL OR TypeSurete = @t",
            r => (Type: r.IsDBNull(0) ? null : T(r, 0), Nom: T(r, 1), Valeur: T(r, 2), Activation: r.GetDateTime(3)));
        var actes = await Lire("""
            SELECT p.TypeSurete, c.Code, c.Libelle, c.EstDateObligatoire, p.EstAuteurObligatoire FROM rcs.ActeParTypeSurete AS p JOIN rcs.TypeActeSurete AS c ON c.Code = p.TypeActe
            WHERE p.EstAdmisInscription = 1 AND (@t IS NULL OR p.TypeSurete = @t) ORDER BY ISNULL(c.Ordre, 2147483647), c.Libelle, c.Code
            """, r => (Type: T(r, 0), Acte: new ActeAdmis(T(r, 1), T(r, 2), r.GetBoolean(3), r.GetBoolean(4))));
        return await Lire("SELECT Code, Libelle, ValiditeAnnees, ValiditeMois, EstMontantObligatoire FROM rcs.TypeSurete WHERE @t IS NULL OR Code = @t ORDER BY Code", r =>
        {
            var type = T(r, 0);
            var siens = Reglages(reglages, type, date);
            siens.TryAdd("NbAnneeDeValidite", T(r, 2));
            siens.TryAdd("NbMoisDeValidite", T(r, 3));
            if (!r.IsDBNull(4)) siens.TryAdd("IsObliCreEndMontant", r.GetBoolean(4) ? "1" : "0");
            return new TypeRegle(type, T(r, 1), siens, [.. actes.Where(a => a.Type == type).Select(a => a.Acte)]);
        });
    }

    /// <summary>Les listes de choix de l'endettement, lues dans la base du greffe : libelle clair, code garde. Un motif de radiation est un acte que le type admet pour radier
    /// (OPE_ACTE_ENDETTEMENT.cs:75-84) ; un etat d'endettement porte des types d'inscription (OPE_COMMANDE_ETAT.cs:61-74).</summary>
    internal static async Task<Dictionary<string, CodeAChoisir[]>> ListesAsync(SqlConnection cn, CancellationToken ct)
    {
        Task<CodeAChoisir[]> Codes(string table, string condition = "") => InscritsDuDossier.CodesAsync(cn, ListeDeCodes.ChoixSql(table, condition), ct);
        // RIG v2 garde les types sur bateau hors de sa liste de saisie (R_TYPEINSCRI_UTILISABLE_SAISIE = 0) : ils ont leurs propres entrees de menu (INSBAT, INS_HF). Ici, une seule liste.
        CodeAChoisir[] types = await Codes("rcs.TypeSurete");
        types = [.. types, .. (await InscritsDuDossier.CodesAsync(cn, $"SELECT Code, Libelle FROM rcs.TypeSurete WHERE Code IN ({string.Join(", ", TypesBateau.Select(t => $"N'{t}'"))}) ORDER BY Libelle", ct)).Where(b => types.All(t => t.Code != b.Code))];
        types = [.. types.Select(t => t with { Libelle = Contrats.EcransGeneres.TypesInscription.Libelle(t.Code) ?? t.Libelle })];
        var listes = new Dictionary<string, CodeAChoisir[]>(StringComparer.Ordinal)
        {
            [TypesInscription] = types,
            [TypesEtat] = types,
            [TypesMention] = await Codes("rcs.TypeMentionSurete"),
            [Actes] = await Codes("rcs.TypeActeSurete", "EXISTS (SELECT 1 FROM rcs.ActeParTypeSurete AS p WHERE p.TypeActe = Code AND p.EstAdmisInscription = 1)"),
            [MotifsRadiation] = await Codes("rcs.TypeActeSurete", "EXISTS (SELECT 1 FROM rcs.ActeParTypeSurete AS p WHERE p.TypeActe = Code AND p.EstAdmisRadiation = 1)"),
            [Formes] = await InscritsDuDossier.CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM ref.FormeJuridique WHERE EstActif = 1 ORDER BY 2", ct),
            [Greffes] = await InscritsDuDossier.CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(Libelle), ''), Code) FROM ref.Greffe WHERE EstActif = 1 ORDER BY 2", ct),
            [Civilites] = await InscritsDuDossier.ReferenceAsync(cn, ListesReference.Civilites, ct),
            [Monnaies] = await Codes("ref.Monnaie"),
            [TypesBien] = await Codes("rcs.TypeBien"),
            // La categorie 12 est celle des parts, qui ont leur etape.
            [Voies] = await InscritsDuDossier.ReferenceAsync(cn, ListesReference.TypesVoie, ct),
            // Le motif d'une reclamation, d'un refus ou d'une attente ; une formalite d'Infogreffe a les siens (ULT_COMBO_CODE_MOTIF.cs:26).
            [MotifsReclamation] = await Codes("ref.Motif", $"{ColonneMotif} <> 0"),
            [MotifsRsm] = await Codes("ref.Motif", $"{ColonneMotifRsm} <> 0"),
            [ModesPaiement] = await InscritsDuDossier.CodesAsync(cn, "SELECT R_MODEPAIEME_VALEUR, R_MODEPAIEME_LIBELLE_ECRAN FROM v2.MODE_PAIEMENT WHERE R_MODEPAIEME_UTILISABLE_SAISIE = 1 ORDER BY 2", ct),
            [CategoriesBien] = await Codes("rcs.CategorieBien", "RTRIM(Code) <> '12'"),
        };
        await using var cmd = new SqlCommand("SELECT TypeSurete, TypeActe, EstAdmisInscription, EstAdmisRadiation FROM rcs.ActeParTypeSurete", cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var couples = new List<(string Type, string Acte, bool Inscription, bool Radiation)>();
        while (await r.ReadAsync(ct)) couples.Add((r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetBoolean(2), r.GetBoolean(3)));
        foreach (var type in couples.GroupBy(c => c.Type))
        {
            listes[$"{Actes} {type.Key}"] = [.. listes[Actes].Where(a => type.Any(c => c.Inscription && c.Acte == a.Code))];
            listes[$"{MotifsRadiation} {type.Key}"] = [.. listes[MotifsRadiation].Where(a => type.Any(c => c.Radiation && c.Acte == a.Code))];
        }
        return CodeAChoisir.SansCodes(listes);
    }

    /// <summary>Ce que l'ecran « Saisir une inscription » reçoit : ses listes et la regle de chaque type, a la date du jour.</summary>
    internal static async Task<ChoixEcran> ChoixAsync(SqlConnection cn, CancellationToken ct)
        => new(null, new Dictionary<string, InscritAuDossier[]>(), await ListesAsync(cn, ct))
        {
            Regles = (await TypesAsync(cn, null, DateTime.Today, null, ct)).ToDictionary(t => t.Code, Regle, StringComparer.Ordinal),
        };

    /// <summary>Ce que recoivent les ecrans d'une inscription EXISTANTE (radier, renouveler, corriger, mentionner ; lot 4 du plan-502d009e, 30/12/2026) : les memes listes, les types de mention
    /// que chaque type d'inscription admet, les motifs d'une reclamation, d'une attente ou d'un refus, et les codes des tableaux de son contenu (ContenuInscriptionV2).</summary>
    internal static async Task<ChoixEcran> ChoixExistantesAsync(SqlConnection cn, CancellationToken ct)
    {
        Task<CodeAChoisir[]> Codes(string table, string condition = "") => InscritsDuDossier.CodesAsync(cn, ListeDeCodes.ChoixSql(table, condition), ct);
        var listes = await ListesAsync(cn, ct);
        foreach (var type in listes[TypesEtat])
            listes[$"{TypesMention} {type.Code}"] = [.. listes[TypesMention].Where(m => !TypesDeLaMention.TryGetValue(m.Code, out var admis) || admis.Split(';').Contains(type.Code))];
        listes[MotifsDecision] = await Codes("ref.Motif", $"{EcrivainInscriptionsEndettement.ColonneMotif} = 1 OR {ColonneMotifRsm} <> 0");
        listes["monnaies"] = await Codes("ref.Monnaie");
        listes["categoriesBien"] = await Codes("rcs.CategorieBien");
        listes["typesBien"] = await Codes("rcs.TypeBien");
        listes["formes"] = await Codes("ref.FormeJuridique");
        listes["greffes"] = await InscritsDuDossier.CodesAsync(cn, "SELECT Code, COALESCE(NULLIF(RTRIM(Libelle), ''), Code) FROM ref.Greffe WHERE EstActif = 1 ORDER BY 2", ct);
        foreach (var liste in new[] { ListesReference.Civilites, ListesReference.Pays, ListesReference.Nationalites }) listes[liste] = await InscritsDuDossier.ReferenceAsync(cn, liste, ct);
        listes["qualitesDebiteur"] = [new("PROPRIETAIRE", "Propriétaire"), new("LOCAT_AVEC_AVIS", "Locataire avec avis au propriétaire"), new("LOCAT_SANS_AVIS", "Locataire sans avis au propriétaire")];
        return new ChoixEcran(null, new Dictionary<string, InscritAuDossier[]>(), CodeAChoisir.SansCodes(listes));
    }
}
