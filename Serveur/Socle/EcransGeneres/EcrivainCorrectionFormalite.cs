using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction d'une formalité » (PROC_XACTION) : « Enregistrer » ecrit la formalite corrigee et sa demande XACTION validee, comme le processus VB6 de RIG v2
/// (MODELE_PROCESSUS 1499). Les champs et leurs colonnes : FormaliteCorrigeeV2.cs ; la liste et la fiche : LecteurCorrectionFormalite.cs. Lot 2 du plan-30d57fd7, 23/12/2026.
///
/// SOURCES (D:\RigApplication\Source\VB6\Bin Ult, et l'ordre des etapes lu dans RIG_DEV). Un champ que l'ecran n'envoie pas, ou envoie tel que lu, ne change pas.
///   L'ANNONCE BODACC (XRBODAC) :
///     - son etat decide (ULT_CPETIOT\ULT_BODGERETA.cls) : envoyee ou publiee, plus rien ne s'y corrige ; preparee, sa nature ne change plus ;
///     - « Suspendre l'envoi » : a envoyer (1, 8) -> suspendue par le greffe (14), ULT_G0BODSUSP.cls ; « Renvoyer l'annonce » : rejetee, suspendue ou en attente du SIREN (9, 14, 7)
///       -> a envoyer apres suspension (8), ULT_G0BODRENV.cls ;
///     - une nature changee prend le tarif en cours de son type (ULT_MAJTRFBOD.cls), un tarif change son cout et sa monnaie, le cout d'un rectificatif pour une annonce qui en est un
///       (ULT_MAJCOUTBOD.cls) ;
///     - « Un rectificatif », « Une annulation » (ULT_XBODGERREC.cls : une annonce publiee, qui n'est pas une annulation) : une annonce NEUVE, a envoyer apres suspension, liee a la
///       precedente (ID_PREC_BOD), que l'action porte desormais (ULT_G0BODREC.cls, ULT_G0BODANN.cls). Le rectificatif recopie tout le texte, ou se posent les corrections de l'agent ;
///       l'annulation, l'identite, la categorie, le greffe et les acquereurs seulement. L'ANCIENNE ANNONCE RESTE TELLE QUE PUBLIEE.
///   LES EVENEMENTS, LES MENTIONS, LES PERSONNES CITEES : chaque ligne se corrige, s'ajoute ou se retire ; une mention ajoutee prend le numero de la formalite (ULT_COP_NUMENT.cls), son
///     affichage au Kbis celui de son code (ULT_R0MOBDIFFU.cls).
///   LE DEPOT (XRDAS_1) : « Non transmis à l'INPI » entraine l'etat INPI de ses actes, refuse si l'un est deja parti ; impose pour une liasse INPI (ULT_R0ENVINPI.cls).
///   LA SUPPRESSION (ULT_SUPPACTX, SUPPINSC, SUPPDEPOT, 1CCINSRCS, 1CCDEPOT, RESTNUM, LIENDMDACT.cls) : la formalite (ses evenements, mentions, inscription, passage CFE, casiers, annonce et
///     action) ou son seul depot, avec ou sans leur numero rendu a sa serie. Refusee pour une formalite du guichet unique, une annonce envoyee, une piece partie a l'INPI, une notification.
///     Le depot supprime et ses actes sont gardes dans DEPOT_RCS_HISTO et ACTE_DEPOSE_HISTO (ULT_7ROLLBACKH.cs), et l'action garde son lien.
///   A CHAQUE PASSAGE : la date de mise a jour du passage CFE (PSSGC_DATE_MAJ : 1 340 des 1 408 formalites corrigees depuis 2025 portent le jour de leur derniere correction) ; la demande XACTION,
///     nommee de l'entreprise (ULT_NOMDEMXACT.cs), « LES_NUMEROS » = numero de formalite, tiret, numero de depot ; l'extrait Kbis (KBISXML_1_PDF, 1 712 corrections sur 1 714).
/// L'ANCIENNE VALEUR : RIG v2 ne la garde que pour une annonce rectifiee et un depot supprime ; la V3 garde en plus chaque valeur d'avant au journal des gestes.
///
/// NON REPRIS (nomme ; le message du geste le dit quand il compte) : la liasse XML du centre de formalites (CFE_LIASSE_XML_FILE, CFEXACTION, EMISCFEX et son edition NUMLIASSE1_1_IMP, 102 corrections
/// sur 1 714) que la V3 ne sait pas composer (PassageCfeV2.cs) ; les infos CFE (RM0) ; le casier judiciaire, qui se corrige par « Correction du casier judiciaire » (PROC_CJRECT) ; l'etat, le
/// traitement et l'avancement de la demande, par « Corriger la demande » (XDEMANDE) ; « Relier à un AP » (BODADDCONF).
/// </summary>
internal sealed partial class EcrivainCorrectionFormalite : IEcrivainEcran
{
    public string Procedure => FormaliteCorrigeeV2.Procedure;

    public string Ecran => "Correction d'une formalité";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les evenements qui prefixent le nom de la demande (ULT_NOMDEMXACT.cs, codesBodacc).</summary>
    private static readonly string[] EvenementsNommes = ["PFUS", "APAF", "PSCIS", "PFUTR", "PTRAT"];

    /// <summary>Une ligne saisie d'une grille : son id (null : neuve) et ses valeurs par colonne de la base.</summary>
    internal sealed record LigneSaisie(int? Id, Dictionary<string, object?> Valeurs);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var idTexte] || !int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Ouvrez une formalité à la fois : rien n'est enregistré.");
        if (await FormaliteCorrigeeV2.LireAsync(geste.Base, geste.Transaction, id, ct) is not { } f)
            return IssueGeste.Refuser("Cette demande n'a pas, ou n'a plus, de formalité au registre : rien n'est enregistré.");
        var erreurs = new List<ChampEnErreur>();
        bool Coche(string section, string champ) => geste.Valeur(section, champ)?.Trim() is "oui" or "true" or "1";

        // 1. LES CHAMPS CHANGES.
        var sets = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        var (avant, apres) = (new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));
        void Changer(string table, string colonne, object? valeur) => (sets.TryGetValue(table, out var s) ? s : sets[table] = new(StringComparer.Ordinal))[colonne] = valeur;
        void Noter(string section, string champ, string de, string vers) => (avant[$"{section} › {champ}"], apres[$"{section} › {champ}"]) = (de, vers);
        foreach (var c in Champs)
        {
            if (c.Lecture || !f.Tables.ContainsKey(c.Table) || geste.Valeur(c.Section, c.Libelle) is not { } saisi) continue;
            var lu = Forme(c.Genre, f.Valeur(c.Table, c.Colonne));
            var texte = saisi.Trim().ReplaceLineEndings("\n");
            if (c.Genre == Genre.Case) texte = texte is "oui" or "true" or "1" ? "oui" : "";
            if (texte == lu) continue;
            if (await ValeurAsync(geste, c.Genre, await LongueurAsync(geste, c.Table, c.Colonne, ct), c.Liste, c.Requis, c.Libelle, texte, ct) is var (valeur, erreur) && erreur is not null)
            {
                erreurs.Add(IssueGeste.Champ(c.Section, c.Libelle, erreur));
                continue;
            }
            Changer(c.Table, c.Colonne, valeur);
            Noter(c.Section, c.Libelle, lu, texte);
        }
        foreach (var (prefixe, colonne) in Adresses)
        {
            if (!f.Tables.ContainsKey(TTexte) || geste.Valeur(Texte, Voie(prefixe)) is not { } voieSaisie) continue;
            var lue = f.Adresses.TryGetValue(prefixe, out var a) ? a : ("", "", "");
            (string Voie, string Cp, string Commune) saisie = (voieSaisie.Trim(), (geste.Valeur(Texte, CodePostal(prefixe)) ?? lue.Item2).Trim(), (geste.Valeur(Texte, Commune(prefixe)) ?? lue.Item3).Trim());
            if (saisie == lue) continue;
            if (saisie is ("", "", "")) { Changer(TTexte, colonne, null); }
            else if (saisie.Cp.Length == 0 || saisie.Commune.Length == 0)
            {
                erreurs.Add(IssueGeste.Champ(Texte, saisie.Cp.Length == 0 ? CodePostal(prefixe) : Commune(prefixe), "Une adresse a son code postal et sa commune."));
                continue;
            }
            else Changer(TTexte, colonne, saisie);
            Noter(Texte, prefixe, string.Join(" ", lue.Item1, lue.Item2, lue.Item3).Trim(), $"{saisie.Voie} {saisie.Cp} {saisie.Commune}".Trim());
        }
        var evenements = await GrilleAsync(geste, "rcs.EvenementRegistre", Evenements, ListeEvenements, ColonnesEvenements, f.Evenements, "Id", erreurs, ct);
        var mentions = await GrilleAsync(geste, "rcs.Mention", Mentions, ListeMentions, ColonnesMentions, f.Mentions, "Id", erreurs, ct);
        var parties = f.Tables.ContainsKey(TTexte) ? await GrilleAsync(geste, "v2.BODACC_RCS_XML_DET", Texte, ListeParties, ColonnesParties, f.Parties, "BDCRCXD_ID_BDCRCXD", erreurs, ct) : null;
        if (parties?.FirstOrDefault(p => !TypesPartie.Contains(p.Valeurs["BDCRCXD_TYPE_DETAIL"] as string)) is not null)
            erreurs.Add(IssueGeste.Champ(Texte, ListeParties, $"Le type d'une personne citée est {string.Join(", ", TypesPartie)}."));
        foreach (var (section, champ, saisies, lues, cle, colonnes) in new[]
                 {
                     (Evenements, ListeEvenements, evenements, f.Evenements, "Id", ColonnesEvenements), (Mentions, ListeMentions, mentions, f.Mentions, "Id", ColonnesMentions),
                     (Texte, ListeParties, parties, f.Parties, "BDCRCXD_ID_BDCRCXD", ColonnesParties),
                 })
            if (saisies is not null) Noter(section, champ, Grille(lues, cle, colonnes), geste.Valeur(section, champ)!);
        if (mentions is { Count: > 0 } && f.Valeur(TAction, "IdDossier") is null)
            erreurs.Add(IssueGeste.Champ(Mentions, ListeMentions, "Une formalité sans dossier au registre ne porte pas de mention."));

        // 2. L'ANNONCE : son etat, l'envoi, le rectificatif.
        var (envoi, suite, etat) = ((geste.Valeur(Annonce, Envoi) ?? "").Trim(), (geste.Valeur(Annonce, Suite) ?? "").Trim(), f.Etat);
        if (suite.Length > 0)
        {
            if (suite is not (Rectificatif or Annulation)) erreurs.Add(IssueGeste.Champ(Annonce, Suite, $"« {suite} » : choisissez « {Rectificatif} » ou « {Annulation} »."));
            else if (etat != Publie || f.Texte(TBodacc, "BDCCR_TYPE_ANNONCE") == Suppressive)
                erreurs.Add(IssueGeste.Champ(Annonce, Suite, "Seule une annonce publiée, qui n'est pas elle-même une annulation, se rectifie ou s'annule."));
            if (envoi.Length > 0) erreurs.Add(IssueGeste.Champ(Annonce, Envoi, "L'annonce publiée ne se suspend plus : la nouvelle annonce partira d'elle-même."));
        }
        else if (Figee(etat))
        {
            foreach (var cle in apres.Keys.Where(k => k.StartsWith(Annonce + " › ", StringComparison.Ordinal) || k.StartsWith(Texte + " › ", StringComparison.Ordinal)))
                erreurs.Add(new ChampEnErreur(cle, etat == Publie ? $"L'annonce est publiée : elle ne se corrige plus. Choisissez « {Rectificatif} » dans « {Suite} »."
                    : "L'annonce est envoyée : elle ne se corrige plus. Attendez sa publication pour la rectifier."));
            if (envoi.Length > 0) erreurs.Add(IssueGeste.Champ(Annonce, Envoi, "L'annonce est déjà envoyée."));
        }
        else if (envoi.Length > 0)
        {
            var vers = (envoi, etat) switch { (Suspendre, AEnvoyer or ApresSuspension) => Suspendu, (Renvoyer, Rejet or Suspendu or AttenteSiren) => ApresSuspension, _ => null };
            if (vers is null) erreurs.Add(IssueGeste.Champ(Annonce, Envoi, envoi == Suspendre ? "Seule une annonce à envoyer se suspend." : "Seule une annonce suspendue, rejetée ou en attente du SIREN se renvoie."));
            else { Changer(TBodacc, "BDCCR_ETAT_BODACC", vers); Noter(Annonce, Envoi, etat, vers); }
        }
        if (etat == Prepare && sets.GetValueOrDefault(TBodacc)?.ContainsKey("BDCCR_TYPE_BODACC") == true)
            erreurs.Add(IssueGeste.Champ(Annonce, NatureAnnonce, "L'annonce est préparée pour l'envoi : sa nature ne change plus."));
        await TariferAsync(geste, sets, suite.Length > 0 || f.Texte(TBodacc, "BDCCR_TYPE_ANNONCE") is Rectification or Suppressive, ct);

        // 3. LE DEPOT ET LA SUPPRESSION.
        var actesInpi = await DepotAsync(geste, f, sets, erreurs, ct);
        var (supprimer, supprimerDepot) = (Coche(Suppression, SupprimerFormalite), Coche(Suppression, SupprimerDepot));
        if (supprimer || supprimerDepot)
        {
            if (apres.Count > 0 || envoi.Length > 0 || suite.Length > 0) erreurs.Add(IssueGeste.Champ(Suppression, supprimer ? SupprimerFormalite : SupprimerDepot, "Supprimez sans rien corriger d'autre, ou annulez vos corrections."));
            erreurs.AddRange(await ControlerSuppressionAsync(geste, f, supprimer, supprimerDepot, ct));
        }
        else if (Coche(Suppression, LibererFormalite) || Coche(Suppression, LibererDepot))
            erreurs.Add(IssueGeste.Champ(Suppression, Coche(Suppression, LibererFormalite) ? LibererFormalite : LibererDepot, "Un numéro ne se libère qu'avec la suppression de ce qui le porte."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs.DistinctBy(e => (e.Champ, e.Message))]);

        // 4. L'ECRITURE.
        var maintenant = geste.Maintenant;
        var suites = new List<string>();
        var numeros = (Formalite: f.Texte(TInscription, "NumeroChrono"), Depot: f.Texte(TDepot, "NumeroDepot"));
        var supprimes = "";
        if (supprimer || supprimerDepot)
            supprimes = await SupprimerAsync(geste, f, supprimer, supprimerDepot, Coche(Suppression, LibererFormalite), Coche(Suppression, LibererDepot), suites, ct);
        else
        {
            if (suite.Length > 0) suites.Add(await PublierEnsuiteAsync(geste, f, suite, sets, parties, ct));
            foreach (var (table, valeurs) in sets.Where(s => suite.Length == 0 || s.Key is not (TBodacc or TTexte)))
                await MettreAJourAsync(geste, table, f.Cle(table)!.Value, valeurs, ct);
            if (evenements is not null) await EcrireGrilleAsync(geste, "rcs.EvenementRegistre", "Id", f.Evenements, evenements, new() { ["IdAction"] = f.Cle(TAction) }, ct);
            if (mentions is not null)
            {
                foreach (var m in mentions)
                {
                    var lue = f.Mentions.FirstOrDefault(x => m.Id is not null && Convert.ToInt32(x["Id"], CultureInfo.InvariantCulture) == m.Id);
                    if (lue is not null && Equals(Forme(Genre.Texte, lue["TypeMention"]), m.Valeurs["TypeMention"])) continue;
                    await using var r = await geste.LireAsync("SELECT EstDiffusableKbis FROM rcs.TypeMention WHERE Code = @c", ct, new SqlParameter("@c", m.Valeurs["TypeMention"]));
                    m.Valeurs["EstDiffusable"] = await r.ReadAsync(ct) && r[0] is true;
                }
                await EcrireGrilleAsync(geste, "rcs.Mention", "Id", f.Mentions, mentions,
                    new() { ["IdAction"] = f.Cle(TAction), ["IdDossier"] = f.Valeur(TAction, "IdDossier"), ["NumeroMention"] = numeros.Formalite.Length > 0 ? numeros.Formalite : null }, ct);
            }
            if (parties is not null && suite.Length == 0) await EcrirePartiesAsync(geste, f.Cle(TTexte)!.Value, f.Parties, parties, ct);
            if (actesInpi is { } etatInpi)
                await geste.EcrireAsync("UPDATE rcs.ActeDepose SET EtatInpi = @e, EtatInpiDonnees = @e WHERE IdDepot = @d AND EtatInpi = @avant", ct,
                    new SqlParameter("@e", etatInpi), new SqlParameter("@avant", etatInpi == "0" ? "1" : "0"), new SqlParameter("@d", f.Cle(TDepot)));
            if (f.Cle(TPassage) is { } passage)
                await geste.EcrireAsync("UPDATE rcs.PassageCfe SET ModifieLe = @jour WHERE Id = @id", ct, new SqlParameter("@jour", maintenant.Date), new SqlParameter("@id", passage));
        }

        // 5. LA DEMANDE DU PASSAGE.
        var nom = await NomAsync(geste, f, evenements, ct) + supprimes;
        var (idTrace, trace, refus) = await CorrectionDemandeV2.TracerAsync(geste, Processus, nom, f.Id, ct);
        if (trace is null) return IssueGeste.Refuser(refus!);
        var (resteFormalite, resteDepot) = (supprimer ? "" : numeros.Formalite, supprimer || supprimerDepot ? "" : numeros.Depot);
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET NumeroIndicatif = NULLIF(@gestion, ''), Numeros = NULLIF(@numeros, '') WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}{DemandesRcs.Lier("IdAction", "@action", "@id")}
            """, ct, new SqlParameter("@gestion", sets.GetValueOrDefault(TDemande)?.GetValueOrDefault("NumeroIndicatif") as string ?? f.Texte(TDemande, "NumeroIndicatif")),
            new SqlParameter("@dossier", System.Data.SqlDbType.Int) { Value = f.Valeur(TAction, "IdDossier") ?? f.Valeur(TDemande, "IdDossier") ?? DBNull.Value },
            new SqlParameter("@action", System.Data.SqlDbType.Int) { Value = supprimer ? DBNull.Value : f.Cle(TAction)! }, new SqlParameter("@numeros", resteFormalite.Length + resteDepot.Length == 0 ? "" : $"{resteFormalite}-{resteDepot}"),
            new SqlParameter("@id", idTrace));
        if (!Coche(SectionEditions, SansKbis))
        {
            int? agent = null;
            await using (var r = await geste.LireAsync("SELECT k.IdV2 FROM rcs.Demande AS d JOIN soc.Compte AS k ON k.Id = d.IdCompte WHERE d.Id = @id", ct, new SqlParameter("@id", idTrace)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) agent = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
            await LignesEditionV2.AjouterAsync(geste, idTrace, "KBISXML_1_PDF", 1, null, "sceau-et-signature", ct, 1, "SB", rectoVerso: true, idUtilisateur: agent, imprimer: false);
            suites.Add("extrait Kbis dans la file des éditions");
        }
        if (sets.ContainsKey(TPassage) && f.Texte(TPassage, "CentreFormalites") != "J") suites.Add("la liasse XML du centre de formalités n'est pas refaite par la V3");
        var quoi = numeros.Formalite.Length > 0 ? $"la formalité {numeros.Formalite}" : numeros.Depot.Length > 0 ? $"le dépôt {numeros.Depot}" : $"la formalité de la demande {f.Numero}";
        string Accorde(string participe) => quoi.StartsWith("le ", StringComparison.Ordinal) ? participe : participe + "e";
        var message = supprimer ? $"{Majuscule(quoi)} est {Accorde("supprimé")}" : supprimerDepot ? $"Le dépôt {numeros.Depot} est supprimé" : apres.Count == 0 && suite.Length == 0 ? $"{Majuscule(quoi)} est {Accorde("enregistré")}, sans changement" : $"{Majuscule(quoi)} est {Accorde("corrigé")}";
        return IssueGeste.Ecrit($"{message} dans la base du greffe, demande {trace} validée{(suites.Count == 0 ? "" : " ; " + string.Join(" ; ", suites))}.", [idTexte],
            new TraceGeste("dossier", $"{quoi} ({(f.Designation.Length > 0 ? f.Designation : f.Texte(TDemande, "Nom"))})", idTexte, supprimer ? "a supprime" : "a modifie",
                supprimer || supprimerDepot ? new { f.Tables, f.Evenements, f.Mentions, f.Parties } : avant, supprimer ? null : supprimerDepot ? new { Depot = "supprimé" } : new { Demande = trace, Suite = suite, Valeurs = apres }));
    }

    private static string Majuscule(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Le nom de la demande XACTION (ULT_NOMDEMXACT.cs) : l'entreprise, precedee du libelle de l'evenement d'une fusion ou d'un apport ; sans entreprise, le nom de la demande corrigee.</summary>
    private static async Task<string> NomAsync(GesteEnCours geste, Lue f, List<LigneSaisie>? evenements, CancellationToken ct)
    {
        var nom = f.Designation.Length > 0 ? f.Designation : f.Texte(TDemande, "Nom");
        var codes = evenements?.Select(e => e.Valeurs["TypeEvenement"] as string) ?? f.Evenements.Select(e => (e["TypeEvenement"] as string)?.Trim());
        if (codes.FirstOrDefault(c => EvenementsNommes.Contains(c)) is not { } code) return nom;
        await using var r = await geste.LireAsync("SELECT LibelleEdition FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "LibelleEdition") is { Length: > 0 } libelle && !nom.StartsWith(libelle + " : ", StringComparison.Ordinal) ? $"{libelle} : {nom}" : nom;
    }

    /// <summary>La valeur a ecrire d'une saisie, ou ce qui l'empeche.</summary>
    internal static async Task<(object? Valeur, string? Erreur)> ValeurAsync(GesteEnCours geste, Genre genre, int max, string? liste, bool requis, string libelle, string texte, CancellationToken ct)
    {
        if (genre == Genre.Case) return (texte == "oui", null);
        if (texte.Length == 0) return requis ? (null, CreationV2.Obligatoire(libelle)) : (null, null);
        if (genre == Genre.Date) return ListeSaisie.Date(texte) is { } d && d.Year is > 1752 and < 9999 ? (d, null) : (null, $"« {libelle} » : {texte} n'est pas une date.");
        if (genre == Genre.Montant)
            return decimal.TryParse(texte.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? (m, null) : (null, $"« {libelle} » : {texte} n'est pas un montant.");
        if (genre == Genre.Entier && !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return (null, $"« {libelle} » : {texte} n'est pas un nombre entier.");
        if (max > 0 && texte.Length > max) return (null, $"« {libelle} » : {max} caractères au plus.");
        if (liste is not null && !await CodeConnuAsync(geste, liste, texte, ct)) return (null, $"« {libelle} » : le code « {texte} » n'existe pas.");
        return (texte, null);
    }

    /// <summary>La longueur que la base donne a une colonne de texte ; 0, sans limite. Un texte trop long se dit sur son champ, au lieu d'une erreur de la base.</summary>
    internal static async Task<int> LongueurAsync(GesteEnCours geste, string table, string colonne, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA + '.' + TABLE_NAME = @t AND COLUMN_NAME = @c", ct, new SqlParameter("@t", table), new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Math.Max(0, r.GetInt32(0)) : 0;
    }

    /// <summary>Le code existe-t-il dans la liste de RIG v2 ? Une liste que la base n'a pas ne controle rien.</summary>
    private static async Task<bool> CodeConnuAsync(GesteEnCours geste, string liste, string code, CancellationToken ct)
    {
        string table, colonne;
        if (ListeDeCodes.Neuves.TryGetValue(liste, out var neuve)) (table, colonne) = (neuve, "Code");
        else
        {
            table = "v2." + liste;
            var colonnes = await LectureDemande.ColonnesAsync(geste.Base, geste.Transaction, table, ct);
            if (colonnes.FirstOrDefault(c => c.EndsWith("_VALEUR", StringComparison.Ordinal)) is not { } valeur) return true;
            colonne = valeur;
        }
        await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {colonne} = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les lignes saisies d'une grille ; null si l'ecran ne l'envoie pas ou l'envoie telle que lue.</summary>
    internal static async Task<List<LigneSaisie>?> GrilleAsync(GesteEnCours geste, string table, string section, string champ, Colonne[] colonnes, List<Dictionary<string, object?>> lues, string cle,
                                                              List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        if (geste.Valeur(section, champ) is not { } saisi) return null;
        List<Dictionary<string, string>> lignes;
        try { lignes = [.. (JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(saisi.Trim().Length == 0 ? "[]" : saisi) ?? []).Select(l => l.ToDictionary(c => c.Key, c => c.Value.ToString().Trim().ReplaceLineEndings("\n")))]; }
        catch (JsonException) { erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » est illisible : rien n'est enregistré.")); return null; }
        var rendues = new List<LigneSaisie>();
        var change = lignes.Count != lues.Count;
        // Le dernier numero d'ordre de la liste : une ligne sans numero prend le suivant.
        var dernier = lignes.Select(l => int.TryParse(l.GetValueOrDefault("Ordre"), NumberStyles.None, CultureInfo.InvariantCulture, out var o) ? o : 0).DefaultIfEmpty(0).Max();
        foreach (var (ligne, rang) in lignes.Where(l => l.Any(c => c.Value.Length > 0)).Select((l, i) => (l, i + 1)))
        {
            var id = ligne.TryGetValue("id", out var i) && int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
            var lue = id is null ? null : lues.FirstOrDefault(l => Convert.ToInt32(l[cle], CultureInfo.InvariantCulture) == id);
            if (id is not null && lue is null) { erreurs.Add(IssueGeste.Champ(section, champ, $"La ligne {rang} n'existe plus dans la base : rouvrez la formalité.")); continue; }
            var valeurs = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var c in colonnes)
            {
                var texte = ligne.GetValueOrDefault(c.Titre) ?? "";
                if (lue is not null && texte == Cellule(c.Genre, lue.GetValueOrDefault(c.Nom))) { valeurs[c.Nom] = lue.GetValueOrDefault(c.Nom) is string t ? t.Trim() : lue.GetValueOrDefault(c.Nom); continue; }
                change = true;
                if (lue is null && texte.Length == 0) texte = c.Defaut;
                if (c.Genre == Genre.Case && texte.ToLowerInvariant() is not ("" or "oui" or "non" or "o" or "n"))
                { erreurs.Add(IssueGeste.Champ(section, champ, $"Ligne {rang}, « {c.Titre} » : écrivez oui ou non.")); continue; }
                if (c.Nom == "Ordre")
                {
                    // Vide : a la suite (1NU01, numero d'ordre a l'edition).
                    if (texte.Length > 0 && !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out _)) erreurs.Add(IssueGeste.Champ(section, champ, $"Ligne {rang}, « Ordre » : un nombre est attendu."));
                    else valeurs[c.Nom] = texte.Length > 0 ? int.Parse(texte, CultureInfo.InvariantCulture) : ++dernier;
                    continue;
                }
                var (valeur, erreur) = await ValeurAsync(geste, c.Genre, await LongueurAsync(geste, table, c.Nom, ct), c.Liste, c.Requis, c.Titre, c.Genre == Genre.Case ? texte.StartsWith("o", StringComparison.OrdinalIgnoreCase) ? "oui" : "" : texte, ct);
                if (erreur is not null) erreurs.Add(IssueGeste.Champ(section, champ, $"Ligne {rang} : {erreur}"));
                valeurs[c.Nom] = valeur;
            }
            rendues.Add(new LigneSaisie(id, valeurs));
        }
        return change ? rendues : null;
    }

    private static async Task<object?> ColonneAsync(GesteEnCours geste, object? valeur, CancellationToken ct)
        => valeur is (string voie, string cp, string commune) ? await DirigeantsV2.AdresseAsync(geste, "", "", voie, "", cp, commune, ct) : valeur;

    internal static async Task MettreAJourAsync(GesteEnCours geste, string table, int cle, Dictionary<string, object?> valeurs, CancellationToken ct)
    {
        var p = new List<SqlParameter> { new("@cle", cle) };
        foreach (var (v, i) in valeurs.Values.ToList().Select((v, i) => (v, i))) p.Add(new SqlParameter("@v" + i, await ColonneAsync(geste, v, ct) ?? DBNull.Value));
        await geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", valeurs.Keys.Select((c, i) => $"{c} = @v{i}"))} WHERE {Cles.GetValueOrDefault(table, "Id")} = @cle", ct, [.. p]);
    }

    /// <summary>Corrige, ajoute et retire les lignes d'une grille ; <paramref name="liens"/> : ce que porte une ligne neuve en plus de sa saisie.</summary>
    internal static async Task EcrireGrilleAsync(GesteEnCours geste, string table, string cle, List<Dictionary<string, object?>> lues, List<LigneSaisie> saisies, Dictionary<string, object?> liens, CancellationToken ct)
    {
        foreach (var retiree in lues.Select(l => Convert.ToInt32(l[cle], CultureInfo.InvariantCulture)).Where(i => saisies.All(s => s.Id != i)))
            await geste.EcrireAsync($"DELETE FROM {table} WHERE {cle} = @id", ct, new SqlParameter("@id", retiree));
        foreach (var s in saisies)
        {
            if (s.Id is not { } id)
            {
                await geste.InsererAsync(table, cle, s.Valeurs.Concat(liens).ToDictionary(v => v.Key, v => v.Value), ct);
                continue;
            }
            var lue = lues.First(l => Convert.ToInt32(l[cle], CultureInfo.InvariantCulture) == id);
            var changees = s.Valeurs.Where(v => !Equals(v.Value, lue.GetValueOrDefault(v.Key) is string t ? t.Trim() : lue.GetValueOrDefault(v.Key))).ToList();
            if (changees.Count == 0) continue;
            await geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", changees.Select((c, i) => $"{c.Key} = @v{i}"))} WHERE {cle} = @id", ct,
                [.. changees.Select((c, i) => new SqlParameter("@v" + i, c.Value ?? DBNull.Value)), new SqlParameter("@id", id)]);
        }
    }

    private static Task EcrirePartiesAsync(GesteEnCours geste, int idTexte, List<Dictionary<string, object?>> lues, List<LigneSaisie> saisies, CancellationToken ct)
        => EcrireGrilleAsync(geste, "v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", lues, saisies, new() { ["BDCRCXD_ID_BDCRCX"] = idTexte }, ct);

    /// <summary>Le tarif que donne une nature changee, le cout et la monnaie que donne un tarif change (ULT_MAJTRFBOD.cls, ULT_MAJCOUTBOD.cls).</summary>
    private static async Task TariferAsync(GesteEnCours geste, Dictionary<string, Dictionary<string, object?>> sets, bool rectifie, CancellationToken ct)
    {
        if (!sets.TryGetValue(TBodacc, out var s)) return;
        if (s.TryGetValue("BDCCR_TYPE_BODACC", out var nature) && nature is string && !s.ContainsKey("BDCCR_TARIF_BO_APPLIQUE"))
        {
            await using var r = await geste.LireAsync("SELECT R_TYPEBODACC_TARIF_EN_COURS FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = @t", ct, new SqlParameter("@t", nature));
            if (await r.ReadAsync(ct)) s["BDCCR_TARIF_BO_APPLIQUE"] = FormeLigne.Texte(r, "R_TYPEBODACC_TARIF_EN_COURS") is { Length: > 0 } t ? t : null;
        }
        if (!s.TryGetValue("BDCCR_TARIF_BO_APPLIQUE", out var tarif)) return;
        (s["BDCCR_COUT_BODACC"], s["BDCCR_MONNAIE"]) = tarif is string code ? await CoutAsync(geste, code, rectifie, ct) : (null, null);
    }

    private static async Task<(object? Cout, object? Monnaie)> CoutAsync(GesteEnCours geste, string tarif, bool rectifie, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Montant, MontantRectificatif, Monnaie FROM fac.TarifBodacc WHERE Code = @t", ct, new SqlParameter("@t", tarif));
        if (!await r.ReadAsync(ct)) return (null, null);
        object? V(int i) => r.IsDBNull(i) ? null : r.GetValue(i);
        return (V(rectifie ? 1 : 0), V(2));
    }

    /// <summary>« Un rectificatif » ou « Une annulation » : l'annonce neuve, son texte, ses personnes citees, et le lien de l'action. Rend ce que le message en dit.</summary>
    private static async Task<string> PublierEnsuiteAsync(GesteEnCours geste, Lue f, string suite, Dictionary<string, Dictionary<string, object?>> sets, List<LigneSaisie>? parties, CancellationToken ct)
    {
        var annule = suite == Annulation;
        var ancienne = f.Tables[TBodacc];
        var corrigee = sets.GetValueOrDefault(TBodacc) ?? [];
        object? A(string c) => corrigee.TryGetValue(c, out var v) ? v : ancienne.GetValueOrDefault(c) is string t ? t.Trim() : ancienne.GetValueOrDefault(c);
        var (cout, monnaie) = A("BDCCR_TARIF_BO_APPLIQUE") is string tarif ? await CoutAsync(geste, tarif, true, ct) : (null, null);
        var id = await geste.InsererAsync(TBodacc, "BDCCR_ID_BDCRC", new Dictionary<string, object?>
        {
            ["BDCCR_TYPE_ANNONCE"] = annule ? Suppressive : Rectification, ["BDCCR_ETAT_BODACC"] = ApresSuspension, ["BDCCR_ID_PREC_BOD"] = f.Cle(TBodacc), ["BDCCR_TYPE_BODACC"] = A("BDCCR_TYPE_BODACC"),
            ["BDCCR_BODACC_PREALABLE"] = A("BDCCR_BODACC_PREALABLE") is true, ["BDCCR_AP_SUR_NI"] = A("BDCCR_AP_SUR_NI") is true, ["BDCCR_TARIF_BO_APPLIQUE"] = A("BDCCR_TARIF_BO_APPLIQUE"),
            ["BDCCR_COUT_BODACC"] = cout, ["BDCCR_MONNAIE"] = monnaie, ["BDCCR_ETAT_ELECT"] = false, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = A("BDCCR_CONTROLE_QUALITE_VERIFIE") is true && corrigee.ContainsKey("BDCCR_CONTROLE_QUALITE_VERIFIE"),
        }, ct);
        if (f.Tables.TryGetValue(TTexte, out var texte))
        {
            // L'annulation ne recopie que l'identite, la categorie, le greffe et la radiation (ULT_G0BODANN.cls, RecupererDonneesXMLAnnulation).
            string[] reprises = ["BDCRCX_STATUT_RCS", "BDCRCX_PATRONYME", "BDCRCX_PRENOMS_ETAT_CIVIL", "BDCRCX_NOM_USAGE", "BDCRCX_PSEUDONYME", "BDCRCX_DENOMINATION_USAGE", "BDCRCX_BODACC_CATEGORIE", "BDCRCX_CODE_GREFFE", "BDCRCX_RADIATION"];
            var neuf = texte.Where(c => c.Key is not ("BDCRCX_ID_BDCRCX" or "BDCRCX_ID_BDCRC") && (!annule || reprises.Contains(c.Key) || c.Key == "BDCRCX_VARIABLE")).ToDictionary(c => c.Key, c => c.Value);
            if (annule && neuf.ContainsKey("BDCRCX_VARIABLE")) neuf["BDCRCX_VARIABLE"] = false;
            foreach (var (c, v) in sets.GetValueOrDefault(TTexte) ?? []) neuf[c] = await ColonneAsync(geste, v, ct);
            neuf["BDCRCX_ID_BDCRC"] = id;
            var idTexte = await geste.InsererAsync(TTexte, "BDCRCX_ID_BDCRCX", neuf, ct);
            var citees = parties?.Select(p => p.Valeurs) ?? f.Parties.Select(p => p.Where(c => c.Key is not ("BDCRCXD_ID_BDCRCXD" or "BDCRCXD_ID_BDCRCX")).ToDictionary(c => c.Key, c => c.Value));
            foreach (var p in citees.Where(p => !annule || (p["BDCRCXD_TYPE_DETAIL"] as string)?.Trim() == "ACQ"))
                await geste.InsererAsync("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", new Dictionary<string, object?>(p) { ["BDCRCXD_ID_BDCRCX"] = idTexte }, ct);
        }
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct, new SqlParameter("@b", id), new SqlParameter("@a", f.Cle(TAction)));
        return annule ? "annulation de l'annonce à envoyer" : "rectificatif de l'annonce à envoyer";
    }

    /// <summary>« Non transmis à l'INPI » (ULT_R0ENVINPI.cls) : l'etat INPI que prennent les actes du depot, ou null ; refuse si un acte est deja parti, impose pour une liasse INPI.</summary>
    private static async Task<string?> DepotAsync(GesteEnCours geste, Lue f, Dictionary<string, Dictionary<string, object?>> sets, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        if (sets.GetValueOrDefault(TDepot) is not { } s || !s.TryGetValue("EstEnvoyeInpi", out var v)) return null;
        void Refuser(string message) => erreurs.Add(IssueGeste.Champ(Depot, NonTransmisDepot, message));
        if (f.Texte(TPassage, "CentreFormalites") == "J")
        {
            if (v is not true) Refuser("Un dépôt reçu de l'INPI ne lui est pas transmis : la case reste cochée.");
            return null;
        }
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.ActeDepose WHERE IdDepot = @d AND (ISNULL(EtatInpi, '0') NOT IN ('0', '1', '') OR ISNULL(EtatInpiDonnees, '0') NOT IN ('0', '1', ''))", ct, new SqlParameter("@d", f.Cle(TDepot)));
        await r.ReadAsync(ct);
        if (r.GetInt32(0) > 0) Refuser("État incompatible : des documents sont en cours de transmission, ou déjà transmis à l'INPI.");
        return v is true ? "0" : "1";
    }
}
