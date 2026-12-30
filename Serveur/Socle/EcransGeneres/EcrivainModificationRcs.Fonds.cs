using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;
using Repris = RigV3.Serveur.Socle.EcransGeneres.EcrivainImmatriculation;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE FONDS ET LES AUTRES SOCIETES D'UNE MODIFICATION (lot 14 du plan-30d57fd7, 30/12/2026) : le fonds acheté, apporté ou pris en location-gérance, celui d'une branche, la fusion et l'apport partiel d'actif,
/// les noms de domaine de la société. Commun à MB1, MD1, MB2 et MA1 ; le fonds et son ancien exploitant se saisissent et s'écrivent comme à l'immatriculation (EcrivainImmatriculation.Fonds.cs).
///
/// SOURCE : les textes, ULT_CMPMNTOBS.cls ; l'annonce, ULT_GERBODIMR.cls ; et ce que RIG v2 a écrit dans RIG_DEV aux 569 MB1, 25 MD1, 54 MB2 et 38 MA1 validées depuis 2025 :
///   - DAAC, DAAP, DALG : un principal s'ouvre (EPM) avec son fonds ; OETSA, OETSL : un complémentaire. Le précédent exploitant est une ligne « PE » de l'entourage de l'établissement ;
///   - AFDC, AFDCC, ACHA, RELG, RALG : l'établissement se ferme « M », sa copie porte l'origine, le mode et le fonds nouveaux ;
///   - ABDA, ABDAC : la copie est la même, plus une branche (BRANCHE_ACTIVITE) dont la mutation est celle du fonds ;
///   - un fonds annoncé par un avis préalable (BOAP) attend au dossier, « non qualifié » (NQ) : la formalité le reprend et le ferme, état « S » (ANQ) ;
///   - FUSI, APAF : les sociétés participantes, « FU » et « APA » de l'entourage du dossier.
/// L'ANNONCE : une vente paraît avec le prix et les oppositions, sauf si l'avis préalable l'a déjà dite ; un début d'activité et une location-gérance paraissent alors comme une modification ; une fusion ne paraît que si elle
/// augmente le capital.
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    internal const string EtapeFusion = "Fusion, apport", ChampFusi = "Fusion (FUSI)", ChampApaf = "Apport partiel d'actif (APAF)", ChampAugmentation = "L'opération augmente le capital", ChampParticipantes = "Sociétés participantes",
                          ColonneRole = "Rôle (apporteuse ou bénéficiaire)", ChampNomsDomaine = "Noms de domaine de la société", ColonneMouvementNom = "Mouvement (ajouté ou supprimé)",
                          ColonneBranche = "Branche d'activité", ColonneDebutBranche = "Début de la branche", ColonneAnnonce = "Fonds annoncé";

    // Des propriétés, pas des champs : d'autres fichiers les lisent en initialisant les leurs.
    private static string[] ChampsFusion => [ChampFusi, ChampApaf, ChampAugmentation, ChampParticipantes];

    /// <summary>Un principal s'ouvre : créé, acheté, apporté ou pris en location-gérance.</summary>
    private static bool OuvrePrincipal(string code) => code is "DACR" or "DAAC" or "DAAP" or "DALG";

    /// <summary>Les évènements qui portent un fonds, et l'origine qu'ils disent sans autre précision.</summary>
    private static string? OrigineDe(string code) => code switch { "DAAC" or "OETSA" or "AFDC" or "AFDCC" or "ACHA" or "ABDA" or "ABDAC" => "A", "DAAP" => "AP", "DALG" or "OETSL" or "RELG" => "LG", _ => null };

    /// <summary>Le fonds de l'établissement entier change : l'ancien ne se recopie pas.</summary>
    private static bool ChangeDeFonds(string code) => code is "AFDC" or "AFDCC" or "ACHA" or "RELG" or "RALG";

    /// <summary>L'établissement est donné en location-gérance, ou change de locataire.</summary>
    private static bool Loue(string code) => code is "MLGE" or "MLOG";

    private static bool Branche(string code) => code is "ABDA" or "ABDAC";

    private sealed record Participante(string Denomination, string? Forme, string? Siren, string? Greffe, string? Gestion, AdresseSaisie? Adresse, string Type);

    /// <summary>Le fonds tel qu'il vient d'être écrit : saisi, ou repris du fonds annoncé.</summary>
    private sealed record FondsInscrit(string Code, int IdEtablissement, string Type, int? IdAdresse, string Origine, string Activite, DateTime? Debut, bool Mutation, bool Location, decimal? Montant, string? Monnaie, string? NatureActe,
        DateTime? DateActe, DateTime? EnregistreLe, string? Bureau, string? Dossier, string? Reference, string? Oppositions, string? Journal, DateTime? Parution, int? AdresseAncien, bool AncienSansCivilite, BodaccV2.PrecedentProprietaire? Ancien, string? Civilite);

    private sealed partial class Societe
    {
        public Repris.FondsRepris? Fonds;
        /// <summary>La ligne et l'évènement qui portent le fonds de la demande.</summary>
        public LigneEtablissement? LigneFonds;
        public string? CodeFonds;
        public FondsInscrit? Inscrit;
        public DateTime? PremierAvis;
        /// <summary>Le locataire-gérant qui prend le fonds (MLGE, MLOG) : la personne de l'étape « Précédent exploitant », quand la modification n'inscrit pas d'autre fonds.</summary>
        public Repris.Precedent? Locataire;
        public LigneEtablissement? LigneLocataire;
        public string? Fusion;
        public bool Augmente;
        public string PhraseFusion = "";
        public List<Participante> Participantes { get; } = [];
        public List<(string Nom, bool Ajoute)> NomsDomaine { get; } = [];
        /// <summary>Une vente que nul avis n'a annoncée paraît au BODACC, prix et oppositions compris.</summary>
        public bool AvisPrealable => CodeFonds is not "DALG" && (LigneFonds?.Annonce is not null || Fonds?.PremierAvis is not null);
        public string OrigineFonds => Fonds?.Origine ?? (LigneFonds?.Annonce is not null && OrigineDe(CodeFonds ?? "") == "A" ? "A" : LigneFonds?.Origine is { Length: > 0 } o ? o : OrigineDe(CodeFonds ?? "") ?? "C");
        public bool Vente => CodeFonds is "DAAC" or "DAAP" or "OETSA" or "AFDC" or "ACHA" or "ABDA" && !AvisPrealable && Fonds is { Mutation: true } && OrigineFonds != "ARJ";
    }

    /// <summary>Les fonds annoncés par un avis préalable, encore ouverts au dossier.</summary>
    private static async Task<List<EtablissementActif>> FondsAnnoncesAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "rcs.Etablissement", "OrigineFonds", ct)) return [];
        var liste = new List<EtablissementActif>();
        await using var r = await geste.LireAsync($"""
            SELECT e.Id, ISNULL(RTRIM(e.Nic), ''), ISNULL(RTRIM(a.NomVoie), ''), e.IdAdresse, {Import.Etablissements.ActiviteDe("e")}, e.Ordre FROM rcs.Etablissement AS e LEFT JOIN rcs.Adresse AS a ON a.Id = e.IdAdresse
            WHERE e.IdDossier = @d AND e.TypeAdresse = 'NQ' AND e.EstSupprime = 0 ORDER BY e.Id
            """, ct, new SqlParameter("@d", dossier));
        while (await r.ReadAsync(ct)) liste.Add(new EtablissementActif(r.GetInt32(0), "NQ", r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetInt32(3), r.IsDBNull(4) ? null : r.GetInt32(4), null, r.IsDBNull(5) ? null : r.GetInt32(5)));
        return liste;
    }

    /// <summary>Le fonds annoncé que la ligne reprend : celui qu'elle nomme par sa voie, sinon le seul du dossier pour un achat ; « - » : aucun. Refus s'il ne se retrouve pas.</summary>
    private static (EtablissementActif? Annonce, string? Refus) AnnonceDe(List<EtablissementActif> annonces, string[] codes, string saisi)
    {
        if (!codes.Any(c => OrigineDe(c) is not null) || saisi == Retiree) return (null, saisi is "" or Retiree ? null : "un fonds annoncé ne se reprend que par un achat ou une location-gérance.");
        if (saisi.Length == 0 && !codes.Any(c => OrigineDe(c) == "A")) return (null, null);
        if (saisi.Length == 0)
            return annonces.Count <= 1 ? (annonces.FirstOrDefault(), null) : (null, $"le dossier a {annonces.Count} fonds annoncés ({string.Join(" ; ", annonces.Select(a => a.Voie))}) : dites lequel dans « {ColonneAnnonce} », ou « - » si aucun.");
        return annonces.LastOrDefault(a => string.Equals(a.Voie, saisi, StringComparison.OrdinalIgnoreCase)) is { } trouve ? (trouve, null) : (null, $"« {saisi} » n'est pas un fonds annoncé du dossier.");
    }

    /// <summary>LIT ce que la modification dit du fonds, d'une fusion et des noms de domaine de la société, une fois ses établissements lus.</summary>
    private static async Task LireFondsSocieteAsync(GesteEnCours geste, DossierModifie dossier, Societe s, bool capital, Func<string, string, string, Task> ajouter, List<ChampEnErreur> erreurs, List<string> avertissements, CancellationToken ct)
    {
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        foreach (var l in s.Etablissements)
            if (l.Codes.FirstOrDefault(c => OrigineDe(c) is not null || c == "RALG") is { } code)
            {
                if (s.LigneFonds is null) (s.LigneFonds, s.CodeFonds) = (l, code);
                else if (code != "RALG") avertissements.Add($"Ligne {l.Rang} : le fonds saisi est celui de la ligne {s.LigneFonds.Rang}.");
            }
        if (s.LigneFonds is null && Saisi(geste, Repris.EtapeFonds, Repris.ChampOrigineFonds) is "" or "Création") s.LigneLocataire = s.Etablissements.FirstOrDefault(l => l.Codes.Any(Loue));
        s.Fonds = await Repris.LireFondsAsync(geste, transfert: false, erreurs, ct, avertissements, locataire: s.LigneLocataire is not null);
        if (s.LigneLocataire is { } louee)
        {
            if (Saisi(geste, Repris.EtapePrecedent, Repris.ChampDenominationPrecedent).Length + Saisi(geste, Repris.EtapePrecedent, Repris.ChampPatronymePrecedent).Length > 0) s.Locataire = await Repris.LirePrecedentAsync(geste, erreurs, ct, avertissements);
            else avertissements.Add($"le locataire-gérant de la ligne {louee.Rang} n'est pas nommé : donnez-le à l'étape « {Repris.EtapePrecedent} ».");
        }
        if (s.Fonds is not null && s.LigneFonds is null)
            Rouge(Repris.EtapeFonds, Repris.ChampOrigineFonds, $"Dites à l'étape « {EtapeEtablissements} » quel évènement porte ce fonds : un début d'activité (DAAC, DALG), un établissement ouvert (OETSA, OETSL), ou un fonds qui change (AFDC, ACHA, ABDA, RELG).");
        if (s.Fonds is null && s.LigneFonds is { Annonce: null } sansFonds && s.CodeFonds is not ("RALG" or "OETSL") && erreurs.Count == 0)
            avertissements.Add($"le fonds de la ligne {sansFonds.Rang} n'est pas décrit : ni prix, ni précédent exploitant.");
        s.PremierAvis = s.Fonds?.PremierAvis ?? (s.LigneFonds?.Annonce is null ? null : await PremierAvisAsync(geste, dossier.Id, ct));

        // La fusion, l'apport partiel d'actif : la société et celles qui y ont pris part.
        string S(string champ) => Saisi(geste, EtapeFusion, champ);
        var (fusion, apport) = (Coche(S(ChampFusi)), Coche(S(ChampApaf)));
        if (fusion && apport) Rouge(EtapeFusion, ChampApaf, "Une fusion ou un apport partiel d'actif : pas les deux dans la même modification.");
        s.Fusion = fusion ? "FUSI" : apport ? "APAF" : null;
        s.Augmente = s.Fusion is not null && (capital || Coche(S(ChampAugmentation)));
        if (s.Fusion is null && (Coche(S(ChampAugmentation)) || S(ChampParticipantes).Length > 2)) Rouge(EtapeFusion, ChampFusi, $"Cochez « {ChampFusi} » ou « {ChampApaf} », ou videz cette étape.");
        foreach (var l in ListeSaisie.Lire(S(ChampParticipantes), EtapeFusion, ChampParticipantes, erreurs))
        {
            void RougeLigne(string message) => Rouge(EtapeFusion, ChampParticipantes, $"Ligne {l.Rang} : {message}");
            if (l[ColonneDenomination].Length == 0) { RougeLigne(Manquent([ColonneDenomination])); continue; }
            if ((l[ColonneRole].ToLowerInvariant() switch { "" or "apporteuse" or "société apporteuse" => "A", "bénéficiaire" or "société bénéficiaire" => "B", _ => null }) is not { } type) { RougeLigne($"« {l[ColonneRole]} » : la société est apporteuse ou bénéficiaire."); continue; }
            var siren = l[ColonneSiren].Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length > 0 && !PersonnesRcs.SirenValide(siren)) { RougeLigne($"« {siren} » n'est pas un numéro SIREN."); continue; }
            if (await EtablissementsRcs.GreffeInconnuAsync(geste, l[ColonneGreffe], ct) is { } greffeInconnu) { RougeLigne(greffeInconnu); continue; }
            if (l[ColonneForme].Length > 0 && !await ExisteAsync(geste, "ref.FormeJuridique", l[ColonneForme].ToUpperInvariant(), ct)) { RougeLigne($"« {l[ColonneForme]} » n'est pas une forme juridique de la liste."); continue; }
            if (await PersonnesRcs.TypeVoieInconnuAsync(geste, l[ChampTypeVoie], ct) is { } voieInconnue) { RougeLigne(voieInconnue); continue; }
            s.Participantes.Add(new Participante(l[ColonneDenomination], NulSiVide(l[ColonneForme].ToUpperInvariant()), NulSiVide(siren), NulSiVide(l[ColonneGreffe]), NulSiVide(l[ColonneGestionAssocie].Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant()),
                l[ChampVoie].Length + l[ChampCommune].Length == 0 ? null : new AdresseSaisie(l[ChampNumeroVoie], l[ChampTypeVoie], l[ChampVoie], l[ChampComplement], l[ChampCodePostal], l[ChampCommune], Avant: l[ColonneAvantVoie]), type));
        }
        if (s.Fusion is { } operation)
        {
            // Près de la moitié des fusions n'ont que leur texte : les sociétés y sont nommées à la main.
            if (s.Participantes.Count == 0) avertissements.Add($"aucune société participante n'est saisie : nommez-les dans le texte de la mention, à l'étape « {EtapeAutres} ».");
            await ajouter(operation, EtapeFusion, operation == "FUSI" ? ChampFusi : ChampApaf);
        }

        foreach (var l in ListeSaisie.Lire(Saisi(geste, EtapeSociete, ChampNomsDomaine), EtapeSociete, ChampNomsDomaine, erreurs))
        {
            void RougeLigne(string message) => Rouge(EtapeSociete, ChampNomsDomaine, $"Ligne {l.Rang} : {message}");
            if (l[ColonneNomDomaine].Length is 0 or > 120) { RougeLigne("donnez le nom de domaine (120 caractères au plus)."); continue; }
            if ((l[ColonneMouvementNom].ToLowerInvariant() switch { "" or "ajouté" or "ajout" => true, "supprimé" or "suppression" => false, _ => (bool?)null }) is not { } ajoute) { RougeLigne($"« {l[ColonneMouvementNom]} » : le nom est ajouté ou supprimé."); continue; }
            var inscrit = await NomDomaineSocieteAsync(geste, dossier.Id, l[ColonneNomDomaine], ct) is not null;
            if (ajoute == inscrit) { RougeLigne(ajoute ? "ce nom de domaine est déjà celui de la société." : "ce nom de domaine n'est pas inscrit au dossier."); continue; }
            s.NomsDomaine.Add((l[ColonneNomDomaine], ajoute));
            await ajouter("NODOM", EtapeSociete, ChampNomsDomaine);
        }
    }

    private static async Task<int?> NomDomaineSocieteAsync(GesteEnCours geste, int dossier, string nom, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.NomDomaine WHERE IdDossier = @d AND IdEtablissement IS NULL AND Nom = @n AND ISNULL(Etat, '') <> 'Supprime' ORDER BY Id DESC", ct, new SqlParameter("@d", dossier), new SqlParameter("@n", nom));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Le jour où l'avis préalable du dossier a paru au BODACC ; null s'il n'est pas encore revenu.</summary>
    private static async Task<DateTime?> PremierAvisAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.BODACC", "BDCCR_DATE_PUBLICITE", ct) || !await DemandeClotureeV2.ColonneAsync(geste, "v2.BODACC", "BDCCR_BODACC_PREALABLE", ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) b.BDCCR_DATE_PUBLICITE FROM rcs.Action AS a JOIN v2.BODACC AS b ON b.BDCCR_ID_BDCRC = a.IdAnnonceBodacc WHERE a.IdDossier = @d AND b.BDCCR_BODACC_PREALABLE = 1 ORDER BY a.Id DESC
            """, ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToDateTime(r.GetValue(0), CultureInfo.InvariantCulture).Date : null;
    }

    // ------------------------------------------------------------------ LES ECRITURES

    /// <summary>Pose le fonds sur <paramref name="etablissement"/> : celui que l'agent a saisi, sinon celui de l'avis préalable, dont l'établissement « non qualifié » se ferme ; ajoute sa branche (ABDA, ABDAC). Garde ce qui est écrit
    /// pour la mention et l'annonce.</summary>
    private static async Task PoserFondsAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, LigneEtablissement l, string code, int etablissement, string type, DateTime effet, CancellationToken ct)
    {
        int? branche = null;
        var annonce = l.Annonce;
        var origine = l.Origine is { Length: > 0 } o ? o : ReferenceEquals(l, s.LigneFonds) ? s.OrigineFonds : OrigineDe(code) ?? "C";
        if (Branche(code))
        {
            await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) + 1 FROM rcs.Activite WHERE IdEtablissement = @e AND Niveau = N'Branche'", ct, new SqlParameter("@e", etablissement)))
                branche = await r.ReadAsync(ct) ? r.GetInt32(0) : 1;
            branche = await geste.InsererAsync("rcs.Activite", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = dossier.Id, ["IdEtablissement"] = etablissement, ["Niveau"] = "Branche", ["Ordre"] = branche, ["ActiviteDeclaree"] = l.BrancheActivite.Length > 0 ? l.BrancheActivite : await ActiviteAsync(geste, annonce?.IdActivite, ct),
                ["DateDebut"] = l.DebutBranche ?? effet, ["Importance"] = "1", ["TypeAdresse"] = "BR", ["OrigineFonds"] = origine, ["ModeExploitation"] = origine == "LG" ? "LG" : "D", ["EstPermanente"] = true, ["ModifieLe"] = geste.Maintenant.Date, ["EstSupprimee"] = false,
            }, ct);
        }
        else if (OrigineDe(code) is not null)
            // Ce que la copie a gardé du fonds d'avant (l'achat du bailleur, la location-gérance) ne vaut plus.
            await geste.EcrireAsync("DELETE FROM rcs.OrigineFonds WHERE IdEtablissement = @e AND IdActivite IS NULL", ct, new SqlParameter("@e", etablissement));
        // Ni son précédent exploitant.
        if (ChangeDeFonds(code)) await geste.EcrireAsync("DELETE FROM rcs.Entourage WHERE IdEtablissement = @e AND IdActivite IS NULL AND Role = 'PE'", ct, new SqlParameter("@e", etablissement));
        if (!ReferenceEquals(l, s.LigneFonds) || !string.Equals(code, s.CodeFonds, StringComparison.Ordinal)) return;
        if (s.Fonds is { } f)
        {
            await Repris.EcrireFondsAsync(geste, f, dossier.Id, etablissement, ct, branche);
            // Le fonds annoncé porte aussi les jours de ses avis, que l'agent n'a pas à redire.
            if (annonce is not null) await geste.EcrireAsync("""
                UPDATE rcs.OrigineFonds SET ABodaccPrealable = 1,
                    LienAnnonces = COALESCE(LienAnnonces, (SELECT TOP (1) o.LienAnnonces FROM rcs.OrigineFonds AS o WHERE o.IdEtablissement = @n AND o.Nature = 'Mutation' ORDER BY o.Id DESC)),
                    DateSecondeAnnonce = COALESCE(DateSecondeAnnonce, (SELECT TOP (1) o.DateSecondeAnnonce FROM rcs.OrigineFonds AS o WHERE o.IdEtablissement = @n AND o.Nature = 'Mutation' ORDER BY o.Id DESC))
                WHERE IdEtablissement = @e AND Nature = 'Mutation' AND ISNULL(IdActivite, 0) = @b
                """, ct, new SqlParameter("@e", etablissement), new SqlParameter("@n", annonce.Id), new SqlParameter("@b", branche ?? 0));
        }
        else if (annonce is not null)
        {
            foreach (var (table, filtre) in new[] { ("rcs.OrigineFonds", " AND IdActivite IS NULL"), ("rcs.Entourage", " AND EstSupprime = 0") })
            {
                var lignes = new List<int>();
                await using (var r = await geste.LireAsync($"SELECT Id FROM {table} WHERE IdEtablissement = @e{filtre} ORDER BY Id", ct, new SqlParameter("@e", annonce.Id)))
                    while (await r.ReadAsync(ct)) lignes.Add(r.GetInt32(0));
                foreach (var ligne in lignes)
                    await CopierAsync(geste, table, "Id", ligne, table == "rcs.OrigineFonds"
                        ? new Dictionary<string, object?> { ["IdEtablissement"] = etablissement, ["IdActivite"] = branche, ["IdEntourage"] = null }
                        // Le vendeur de l'avis (PPRO) est le précédent exploitant (PE) de l'établissement.
                        : new Dictionary<string, object?> { ["IdEtablissement"] = etablissement, ["IdActivite"] = branche, ["Role"] = "PE" }, ct);
            }
        }
        if (annonce is not null) await FermerEtablissementAsync(geste, dossier.Id, annonce.Id, annonce.Type, idAction, "S", null, ct);
        s.Inscrit = await FondsInscritAsync(geste, code, etablissement, type, branche, origine, ct);
        await JetonsFondsAsync(geste, s, s.Inscrit, ct);
    }

    /// <summary>Le locataire-gérant sur l'établissement recopié : « LG » de l'entourage, au rang suivant. Un changement de locataire (MLOG) clôt l'ancien, « parti », et nomme les deux dans la mention (TexteEntourage, ULT_CMPMNTOBS.cls).</summary>
    private static async Task PoserLocataireAsync(GesteEnCours geste, DossierModifie dossier, Societe s, LigneEtablissement l, int etablissement, CancellationToken ct)
    {
        var change = l.Codes.Contains("MLOG");
        var texte = "";
        if (change)
        {
            await using (var r = await geste.LireAsync("SELECT Denomination, Prenoms, Patronyme FROM rcs.EntourageNomme WHERE IdEtablissement = @e AND Role = 'LG' AND EstSupprime = 0 ORDER BY Id", ct, new SqlParameter("@e", etablissement)))
                while (await r.ReadAsync(ct)) texte += $"\r\nLocataire gérant partant : {Nomme(NulSiVide(FormeLigne.Texte(r, "Denomination")), FormeLigne.Texte(r, "Prenoms"), FormeLigne.Texte(r, "Patronyme"))}";
            if (s.Locataire is not null)
                await geste.EcrireAsync("UPDATE rcs.Entourage SET EstSupprime = 1, ModificationCfe = 'P', Ordre = 100001 WHERE IdEtablissement = @e AND Role = 'LG' AND EstSupprime = 0", ct, new SqlParameter("@e", etablissement));
            else texte = "";
        }
        if (s.Locataire is { } nouveau && ReferenceEquals(l, s.LigneLocataire))
        {
            var rang = 1;
            await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(Ordre), 0) + 1 FROM rcs.Entourage WHERE IdEtablissement = @e AND IdActivite IS NULL AND EstSupprime = 0", ct, new SqlParameter("@e", etablissement)))
                if (await r.ReadAsync(ct)) rang = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            await Repris.EcrirePrecedentAsync(geste, nouveau, dossier.Id, etablissement, ct, role: "LG", ordre: rang);
            texte += $"\r\nNouveau locataire gérant : {Nomme(nouveau.Denomination, nouveau.Prenoms, nouveau.Patronyme)}";
        }
        if (change) s.Jeton("MLOG", "[ENTOURAGE_LG]", texte);
        static string Nomme(string? denomination, string? prenoms, string? patronyme) => denomination ?? $"{patronyme} {prenoms}".Trim();
    }

    private static async Task<FondsInscrit> FondsInscritAsync(GesteEnCours geste, string code, int etablissement, string type, int? branche, string origine, CancellationToken ct)
    {
        string activite = "";
        DateTime? debut = null;
        int? adresse = null;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(CONVERT(nvarchar(max), a.ActiviteDeclaree), '') AS Activite, {(branche is null ? "e.DateDebut" : "a.DateDebut")} AS Debut, e.IdAdresse
            FROM rcs.Etablissement AS e LEFT JOIN rcs.Activite AS a ON {(branche is null ? "a.IdEtablissement = e.Id AND a.Niveau <> N'Branche'" : "a.Id = @b")} WHERE e.Id = @e
            """, ct, new SqlParameter("@e", etablissement), new SqlParameter("@b", (object?)branche ?? DBNull.Value)))
            if (await r.ReadAsync(ct)) (activite, debut, adresse) = (r.GetString(0), r.IsDBNull(1) ? null : r.GetDateTime(1), r.IsDBNull(2) ? null : r.GetInt32(2));
        BodaccV2.PrecedentProprietaire? ancien = null;
        int? adresseAncien = null;
        string? civilite = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) * FROM rcs.EntourageNomme WHERE IdEtablissement = @e AND ISNULL(IdActivite, 0) = @b AND Role = 'PE' ORDER BY Id DESC", ct, new SqlParameter("@e", etablissement), new SqlParameter("@b", branche ?? 0)))
            if (await r.ReadAsync(ct))
            {
                string? T(string c) => NulSiVide(FormeLigne.Texte(r, c));
                civilite = T("Civilite");
                adresseAncien = r["IdAdresse"] is int a ? a : null;
                ancien = new BodaccV2.PrecedentProprietaire(civilite == "PM" || T("Patronyme") is null, T("Denomination"), T("Patronyme"), T("Prenoms"), T("NomUsage"), T("Siren"), T("CodeGreffe"), T("NumeroGestion")) { NonInscrit = r["EstNonInscrit"] is true };
            }
        await using var m = await geste.LireAsync($"SELECT TOP (1) * FROM rcs.OrigineFonds WHERE IdEtablissement = @e AND {(branche is null ? "IdActivite IS NULL" : "IdActivite = @b")} ORDER BY Id DESC", ct,
            new SqlParameter("@e", etablissement), new SqlParameter("@b", (object?)branche ?? DBNull.Value));
        var ecrit = await m.ReadAsync(ct);
        string? M(string c) => ecrit ? NulSiVide(FormeLigne.Texte(m, c)) : null;
        DateTime? J(string c) => ecrit && m[c] is DateTime d ? d : null;
        return new FondsInscrit(code, etablissement, type, adresse, origine, activite, debut, M("Nature") == "Mutation", M("Nature") == "LocationGerance", ecrit && m["Montant"] is decimal montant ? montant : null, M("Monnaie"), M("NatureActe"),
            J("DateActe"), J("DateEnregistrement"), M("Perception"), M("Volume"), M("Reference"), M("ElectionDomicile"), M("JournalAnnonces"), J("DateAnnonce"), adresseAncien, civilite is null, ancien, civilite);
    }

    /// <summary>Ce que la mention dit du fonds : son prix, son vendeur, sa publicité, le lieu des oppositions ([MUT_...] ; [BA_...] pour une branche).</summary>
    private static async Task JetonsFondsAsync(GesteEnCours geste, Societe s, FondsInscrit f, CancellationToken ct)
    {
        var p = Branche(f.Code) ? "BA" : "MUT";
        var journal = f.Journal is { } j ? (await AvisPrealable.JournalLuAsync(geste, j, ct))?.Nom ?? j : "";
        s.Jeton(f.Code, $"[{p}_MONTANT]", await CapitalEcritAsync(geste, f.Montant, f.Monnaie, ct));
        s.Jeton(f.Code, $"[{p}_JAL]", journal);
        s.Jeton(f.Code, $"[{p}_DATE_JAL]", $"{f.Parution:dd/MM/yyyy}");
        s.Jeton(f.Code, $"[{p}_DOM_ELU]", f.Oppositions ?? s.Fonds?.Oppositions ?? "");
        s.Jeton(f.Code, $"[{p}_VENDEUR]", await VendeurAsync(geste, f, ct));
        if (p == "BA") s.Jeton(f.Code, "[BA_ACT]", f.Activite);
        s.Jeton(f.Code, "[ACTIVITE]", f.Activite);
    }

    /// <summary>« LEYA (439476698 RCS Grenoble) », « Madame Patricia CROSET née MORENO (…) » ; vide sans vendeur inscrit.</summary>
    private static async Task<string> VendeurAsync(GesteEnCours geste, FondsInscrit f, CancellationToken ct)
    {
        if (f.Ancien is not { } a) return "";
        var qui = a.Morale ? a.Denomination ?? ""
            : string.Join(" ", new[] { await DeveloppeAsync(geste, "ref.Civilite", f.Civilite ?? "", ct), a.Prenoms, f.Civilite == "MME" && a.Usage is { } u && u != a.Patronyme ? $"{u} née {a.Patronyme}" : a.Patronyme }.Where(m => !string.IsNullOrWhiteSpace(m)));
        return a.NonInscrit || a.Siren is null ? qui : $"{qui} ({a.Siren} RCS{(a.Greffe is { } g ? $" {await Repris.NomGreffeAsync(geste, g, ct)}" : "")})";
    }

    /// <summary>La fusion, l'apport partiel, les noms de domaine de la société, sa mission (MISSI) et son économie sociale (AESS).</summary>
    private static async Task EcrireFusionAsync(GesteEnCours geste, DossierModifie dossier, int idAction, Societe s, IReadOnlyCollection<string> codes, DateTime effet, CancellationToken ct)
    {
        if (codes.Contains("MISSI")) await geste.EcrireAsync("UPDATE rcs.DossierMorale SET EstMission = 1, DateEffetMission = @e WHERE IdDossier = @d", ct, new SqlParameter("@e", effet), new SqlParameter("@d", dossier.Id));
        if (codes.Contains("AESS")) await geste.EcrireAsync("UPDATE rcs.DossierMorale SET EstEconomieSociale = 1 WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier.Id));
        if (s.NomsDomaine.Count > 0)
        {
            foreach (var (nom, ajoute) in s.NomsDomaine)
                if (ajoute) await geste.InsererAsync("rcs.NomDomaine", "Id", new Dictionary<string, object?> { ["IdDossier"] = dossier.Id, ["IdAction"] = idAction, ["Nom"] = nom, ["Etat"] = "Nouveau" }, ct);
                else await geste.EcrireAsync("UPDATE rcs.NomDomaine SET Etat = 'Supprime', IdAction = @a WHERE Id = @i", ct, new SqlParameter("@a", idAction), new SqlParameter("@i", await NomDomaineSocieteAsync(geste, dossier.Id, nom, ct)));
            s.Jeton("NODOM", "[NOM_DOMAINE_PM]", string.Join("\r\n", s.NomsDomaine.OrderBy(n => n.Ajoute).Select(n => $"{(n.Ajoute ? "Ajout" : "Suppression")} du nom de domaine : {n.Nom} à compter du {effet:dd/MM/yyyy}")));
        }
        if (s.Fusion is not { } fusion) return;
        var (lignes, publiees, rang) = ("", new List<string>(), 0);
        foreach (var p in s.Participantes)
        {
            int? adresse = p.Adresse is { } a ? await AdresseAsync(geste, a.Numero, a.TypeVoie, a.Voie, a.Complement, a.CodePostal, a.Commune, ct, a.Pays, a.Avant) : null;
            var societe = await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Morale, new Dictionary<string, object?> { ["Civilite"] = "PM", ["Denomination"] = p.Denomination, ["FormeJuridique"] = p.Forme, ["SirenDeclare"] = p.Siren }, ct, entreprise: false);
            var radiee = await RadieeLeAsync(geste, p, ct);
            await geste.InsererAsync("rcs.Entourage", "Id", new Dictionary<string, object?>
            {
                ["DateRole"] = radiee, ["SensDateRole"] = radiee is null ? null : "R",
                ["IdDossier"] = dossier.Id, ["IdIdentite"] = societe, ["IdAdresse"] = adresse, ["Role"] = fusion == "FUSI" ? "FU" : "APA", ["TypeRole"] = fusion == "FUSI" ? p.Type : null, ["Ordre"] = ++rang,
                ["CodeGreffe"] = p.Greffe, ["NumeroGestion"] = p.Gestion, ["EstNonInscrit"] = false, ["EstSupprime"] = false, ["ModificationCfe"] = "N",
            }, ct);
            var lieu = adresse is { } i ? await Repris.AdresseSurUneLigneAsync(geste, i, ct) : "";
            var greffe = "";
            if (p.Greffe is { } g)
                await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(Libelle), '') FROM ref.Greffe WHERE Code = @c", ct, new SqlParameter("@c", g))) greffe = await r.ReadAsync(ct) ? r.GetString(0) : "";
            var forme = p.Forme is { } fj ? await DeveloppeAsync(geste, "ref.FormeJuridique", fj, ct) : "";
            if (forme.Length > 0) forme = char.ToLower(forme[0], CultureInfo.GetCultureInfo("fr-FR")) + forme[1..];
            lignes += $"{(forme.Length > 0 ? $" {forme} " : "")}{(lignes.Length + forme.Length > 0 ? "- " : "")}{p.Denomination} {lieu}{(p.Siren is { Length: 9 } n ? $", {n[..3]} {n[3..6]} {n[6..]} RCS {greffe}".TrimEnd() : "")}, société {(p.Type == "A" ? "apporteuse" : "bénéficiaire")}\r\n";
            // La lettre du registre vient du numéro de gestion ; sans lui, elle manque (deux blancs, comme RIG v2).
            var lettre = p.Gestion is { Length: > 4 } ng && char.IsLetter(ng[4]) ? ng[4..5] : "";
            publiees.Add($"{p.Denomination} {(p.Forme is { } f ? await FormeSimplifieeAsync(geste, f, ct) : "")} RCS {lettre} {p.Siren}, {lieu}.");
        }
        s.Jeton(fusion, "[ENTOUR_INSC]", lignes);
        s.Jeton(fusion, "[AUGM_CAP]", s.Augmente ? " ayant entrainé une augmentation de capital " : "");
        s.PhraseFusion = (fusion == "FUSI" ? "Sociétés ayant participé à l'opération de fusion : " : "Apport partiel d'actif : Sociétés ayant participé à l'opération : ") + string.Join(" ", publiees);
    }

    /// <summary>Le jour où la société participante, inscrite à ce greffe, a été radiée ; null si elle ne l'est pas encore. RIG v2 le recopie dans l'entourage, sens « R » (6549249, 6806360, 6994326).</summary>
    private static async Task<DateTime?> RadieeLeAsync(GesteEnCours geste, Participante p, CancellationToken ct)
    {
        // Le numéro de gestion et le SIREN ensemble : le même numéro d'un autre greffe est une autre société.
        if (p is not { Gestion: { } gestion, Siren: { } siren }) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) DateRadiation FROM rcs.Dossier WHERE NumeroGestion = @g AND Siren = @s", ct, new SqlParameter("@g", gestion), new SqlParameter("@s", siren));
        return await r.ReadAsync(ct) && r.GetValue(0) is DateTime jour ? jour.Date : null;
    }

    /// <summary>Le fonds acheté ou pris en location-gérance se facture (article 55), selon ce que RIG v2 a facturé dans RIG_DEV depuis 2025 : un début d'activité par achat, un secondaire acheté, le fonds acheté et la branche,
    /// toujours ; une location-gérance si elle en est une (DALG 12 sur 12, 0 sur 6 autrement) ; l'achat par le locataire-gérant, sauf d'un fonds artisanal ou d'une clientèle (sans mutation) ; l'achat sans avis, pour un achat seul.</summary>
    private static bool FactureFonds(IEnumerable<string> codes, string origine) => codes.Any(c => c switch
    {
        "DAAC" or "DAAP" or "OETSA" or "AFDC" or "ABDA" or "ABDAC" => true,
        "DALG" => origine == "LG",
        "OETSL" => origine is not ("CN" or "GM"),
        "ACHA" => origine is not ("AFA" or "ACL" or "APFA"),
        "AFDCC" => origine == "A",
        _ => false,
    });

    /// <summary>L'annonce d'un GAEC transformé (A0020) dit la société entière : ses gérants en fonction.</summary>
    private static async Task<List<string>> GerantsAsync(GesteEnCours geste, int dossier, string forme, CancellationToken ct)
    {
        var presents = new List<(string Fonction, string Nom, string Prenoms, string Usage)>();
        await using (var r = await geste.LireAsync("SELECT RTRIM(Fonction) AS Fonction, Patronyme, Prenoms, NomUsage FROM rcs.DirigeantNomme WHERE IdDossier = @d AND EstSupprime = 0 AND EstPhysique = 1 ORDER BY Ordre, Id", ct, new SqlParameter("@d", dossier)))
            while (await r.ReadAsync(ct)) presents.Add((FormeLigne.Texte(r, "Fonction") ?? "", FormeLigne.Texte(r, "Patronyme") ?? "", FormeLigne.Texte(r, "Prenoms") ?? "", FormeLigne.Texte(r, "NomUsage") ?? ""));
        var phrases = new List<string>();
        foreach (var p in presents.Where(p => Publiable(p.Fonction, forme)))
            phrases.Add(BodaccV2.PhraseDirigeant(await FonctionAsync(geste, p.Fonction, ct) ?? p.Fonction, p.Nom, p.Prenoms, p.Usage.Length > 0 ? p.Usage : p.Nom));
        return phrases;
    }

    // ------------------------------------------------------------------ L'ANNONCE

    /// <summary>La phrase d'un évènement de ce fichier à l'annonce ; null s'il ne paraît pas. Une vente (<see cref="Societe.Vente"/>) et une fusion se composent une fois écrites (<see cref="AnnonceFondsAsync"/>).</summary>
    private static string? DescriptifFonds(string code, Societe s) => code switch
    {
        "DAAC" or "DAAP" => s.Vente ? AnnonceVente : s.AvisPrealable ? $"Mise en activité de la société suite à {(s.OrigineFonds is "AP" or "APAF" or "APFAV" ? "apport" : "achat")}.{(s.PremierAvis is { } d ? $" Date du premier avis publié au Bodacc : {d:dd/MM/yyyy}." : "")}" : ActiviteOrigine(s),
        "DALG" => ActiviteOrigine(s),
        "OETSA" or "AFDC" or "ACHA" or "ABDA" when s.Vente && s.CodeFonds == code => AnnonceVente,
        "FUSI" or "APAF" when s.Augmente && s.Participantes.Count > 0 => AnnonceFusion,
        "GAEAR" => AnnonceGaec,
        _ => null,
    };

    private const string AnnonceVente = "(vente)", AnnonceFusion = "(fusion)", AnnonceGaec = "Transformation d'un GAEC.";

    private static string ActiviteOrigine(Societe s) => $"Mise en activité de la société. Origine : {Repris.PhraseOrigine(s.OrigineFonds).TrimEnd('.')}.";

    /// <summary>L'évènement qui donne son type à l'annonce : la vente d'abord, dans l'ordre de RIG v2 ; un achat déjà annoncé, ou qui n'est pas une vente, paraît comme une modification (DACR).</summary>
    private static string PremierPublie(IReadOnlyList<(string Code, string? Phrase)> descriptifs, Societe s)
        => descriptifs.Any(d => d.Phrase == AnnonceGaec) ? "GAEAR" : descriptifs.FirstOrDefault(d => d.Phrase == AnnonceVente) is { Code: { } vente } ? vente : descriptifs[0].Code is "DAAC" or "DAAP" ? "DACR" : descriptifs[0].Code;

    /// <summary>Le descriptif entier, ce que l'annonce publie du fonds, et si le capital y est (ni un achat au début de l'activité, ni celui du locataire-gérant).</summary>
    private static async Task<(string Descriptif, BodaccV2.FondsPublie? Fonds, bool Capital)> AnnonceFondsAsync(GesteEnCours geste, DossierModifie dossier, Societe s, IReadOnlyList<(string Code, string? Phrase)> descriptifs, int? siege, CancellationToken ct)
    {
        // Un GAEC transformé ne paraît que pour cela (15 sur 15).
        if (descriptifs.Any(d => d.Phrase == AnnonceGaec)) return (AnnonceGaec, null, true);
        var phrases = descriptifs.Select(d => d.Phrase == AnnonceFusion ? s.PhraseFusion : d.Phrase).ToList();
        if (s.Inscrit is not { } f || !descriptifs.Any(d => d.Code == s.CodeFonds)) return (string.Join(" ", phrases), null, false);
        if (!s.Vente)
            return (string.Join(" ", phrases), s.AvisPrealable ? null : new BodaccV2.FondsPublie(null, null, null, null, null, null, null, false, f.Ancien), s.AvisPrealable);
        var enregistre = f.EnregistreLe is { } e ? $"{(f.Bureau is { } b ? $" enregistré au Service de l'Enregistrement de {b}" : "")} le {e:dd/MM/yyyy}{(f.Dossier is { } n ? $", Dossier {n}" : "")}" : "";
        var acte = f.NatureActe is { } a && f.DateActe is { } d ? $"{AvisPrealable.Actes.Values.FirstOrDefault(x => x.Code == a).Phrase ?? a} en date du {d:dd/MM/yyyy}{enregistre}{(f.Reference is { } r ? $". Référence : {r}" : "")}." : null;
        var apport = s.Fonds?.Nature == Repris.NatureFonds.Apport;
        var administration = phrases.Contains(DescriptifAdministration);
        var parties = phrases.Where(p => p is not (AnnonceVente or DescriptifAdministration)).Append(f.Origine == "APAF" ? null : acte).Append(f.Code is "DAAC" or "DAAP" ? "Mise en activité de la société." : null)
            // Sans adresse, RIG v2 écrit quand même la phrase, vide (PublierEntourage, modFctBodacc.bas:362-374 ; 6831954).
            .Append(f.Ancien is null ? null : $"Adresse de l'ancien propriétaire : {(f.AdresseAncien is { } avant ? await Repris.AdresseSurUneLigneAsync(geste, avant, ct) : "")}.")
            .Append(siege is { } ici ? $"Adresse du nouveau propriétaire : {await Repris.AdresseSurUneLigneAsync(geste, ici, ct)}." : null)
            .Append(administration ? DescriptifAdministration : null)
            .Append(f.Origine == "APAF" ? null : (apport ? "Les déclarations de créance seront reçues" : "Les oppositions seront reçues") + " dans les dix jours suivant la publication prévue à l’article L.141-12 du code de commerce.");
        var qualite = dossier.Secondaire ? "Etablissement secondaire" : EstPrincipal(f.Type) ? "Etablissement principal" : "Etablissement complémentaire";
        var prix = f.Montant is { } m ? $" {m.ToString("0.##", CultureInfo.InvariantCulture)} EUR" : "";
        var origine = f.Code == "ABDA" ? "Nouvelle branche d'activité. Fonds acquis par achat au prix stipulé de" : Repris.PhraseOrigine(f.Origine);
        origine = origine.Replace("Etablissement principal", f.Code == "ACHA" ? $"{qualite} précédemment exploité en location-gérance" : qualite, StringComparison.Ordinal);
        var texte = s.Fonds?.Texte ?? string.Join(" ", parties.Where(p => !string.IsNullOrEmpty(p)));
        geste.Proposer(Repris.EtapeFonds, Repris.ChampTexteAnnonce, texte);
        return (texte, new BodaccV2.FondsPublie(f.IdAdresse, qualite, f.Journal is { } j ? (await AvisPrealable.JournalLuAsync(geste, j, ct))?.Nom ?? j : null, f.Parution, f.Origine == "APAF" ? origine : origine + prix,
            apport ? null : f.Oppositions, apport ? s.Fonds?.Oppositions : null, true, f.Ancien), f.Code is not ("DAAC" or "DAAP" or "ACHA"));
    }
}
