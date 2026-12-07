using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurBeneficiairesDossier;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bénéficiaires d'un dossier » (PROC_BE) : ENREGISTRER l'identite d'un beneficiaire effectif dans sa fiche. Mode d'emploi :
/// EcrivainEcran.cs ; la fiche : LecteurBeneficiairesDossier.cs. Plan « RIG v3 100 % fonctionnel », lot 3, 26/11/2026.
///
/// SOURCE (ancien RIG) : OPE_IDENTITE (PROC_BE\OPE_IDENTITE.cs, zones liees :52-60, DoVerifier :69-95), sauvee par OPE_BE.DoSauve
/// pour un beneficiaire existant : Beneficiaire_Effectif.Sauve (OPE_BE.cs:149-165 ; Beneficiaire_Effectif.cs:614-633).
///
/// CONTROLES DE RIG v2, dans l'ordre, avant toute ecriture (un refus n'ecrit rien) :
///   1. le beneficiaire existe et n'est pas partant (sinon « Bénéficiaire introuvable ») ; seuls les champs de l'identite ;
///   2. obligatoires (MetierObligatoire, OPE_IDENTITE.Designer.cs:89, :107, :125, :144) : patronyme, prenoms de l'etat civil,
///      date de naissance, pays de naissance ; et le lieu de naissance, l'une ou l'autre de ses deux zones (la commune en
///      France, OPE_IDENTITE.cs:99 ; le lieu etranger, Designer :134 et OPE_IDENTITE.cs:113) ;
///   3. la commune de naissance (pays « FRA », lieu renseigne) : RIG v2 la retrouve dans COMMUNE par son nom
///      (ULT_COMBO_COMMUNE_NAISSANCE._GetIdValeurFind, :52-76 : R_COMMUNE_COMMUNE, sans accents, tirets ni apostrophes,
///      AmiString.NoAccentPourCompareSql ; plusieurs homonymes -> la ville sans arrondissement 75000/69000/13000, sinon celle
///      du departement saisi). Saisie et retrouvee, elle s'enregistre sous son nom de la table (OPE_IDENTITE.cs:118-121) et,
///      le departement non saisi, le remplit (_SetDepartement, :132-139). Introuvable : le texte saisi s'enregistre tel quel
///      (:122-124), sans controle de compatibilite -- comme RIG v2, qui ne controle qu'une commune retrouvee (:75-78) ;
///   4. DoVerifier (OPE_IDENTITE.cs:71-93), sur les valeurs saisies : pays « FRA » et departement vide -> « La saisie du
///      département est obligatoire quand le pays de naissance est France » ; commune retrouvee d'un autre departement ->
///      « Le département 75 n'est pas compatible avec la commune NICE » (:79-84) ; pays renseigne autre que « FRA » et
///      departement saisi -> « Le département ne doit pas être renseigné quand le pays de naissance n'est pas France » ;
///   5. la taille des colonnes (RIG_DEV : civilite 10, patronyme, prenoms et nom d'usage 100, departement 3, pays 50, lieu de
///      naissance 50, nationalite 50) et la date ;
///   6. la nationalite (facultative, ultNationalite sans MetierObligatoire, Designer :155-156) changee est dans la liste de la
///      V2 : NATIONALITE, ses valeurs utilisables en saisie (ULT_COMBO_NATIONALITE.cs:15-17 ; comme les listes du Répertoire,
///      UtilisableEnSaisieAsync).
///
/// L'ADRESSE SE LIT SEULEMENT : ultAdresse (Ult_Adresse, OPE_IDENTITE.cs:60) ouvre la recherche d'adresse de RIG, un ecran a
/// part qui rend l'identifiant d'une ADRESSE_BASE partagee (Ult_Adresse.cs:283-301) ; la V3 n'a pas cet ecran (meme raison
/// que pour l'ecran du Répertoire, retire de la V3 le 03/12/2026).
///
/// CE QUI S'ECRIT (v2.BENEFICIAIRE_EFFECTIF) : les colonnes des champs modifies ; un pays vide a l'ouverture vaut « FRA »
/// (OPE_IDENTITE.cs:62-64) et s'enregistre ainsi. Trace : famille « dossier », « a modifie », avant et apres.
///
/// LA DEMANDE BE (PROC_BE.cs:147-155, nom _GetNomDemande :186-200 ; non facturee, PROC_BE.Designer.cs:89) : chaque geste ecrit sa
/// demande BE validee, au nom de RIG v2 -- « Modification bénéficiaire effectif <designation> » (EditBe), « Ajout bénéficiaire
/// effectif <designation> » (AddBe), « Bénéficiaires effectifs <designation> » (ListBe, ou se supprime un beneficiaire) --, sur le
/// dossier (DMND_ID_DSRCS) et son numero de gestion (DMND_NUM_INDICATIF).
///
/// AJOUTER ET SUPPRIMER (lot 7 du plan-0b5d53ce, 03/12/2026 ; gestes nommes de la fiche, ModifierAffaire.cs) :
///   - « Ajouter un bénéficiaire » (mode AddBe : OPE_BE.DoSauve, OPE_BE.cs:150-157) : un beneficiaire NEUF du dossier du beneficiaire
///     ouvert, avec l'identite saisie dans la fiche et les memes controles (2 a 6) ; BENEF_TYPE_MODIF_BE « N », non supprime, date de
///     creation et date d'effet du jour (:152-156) ;
///   - « Supprimer le bénéficiaire » (mode ListBe, operation supprimee : OPE_BE.cs:158-160, Beneficiaire_Effectif.Sauve avec DoDelete) :
///     la ligne est SUPPRIMEE de BENEFICIAIRE_EFFECTIF, avec ses modalites de controle (BEN_EFFEC_MODAL_CTRL, sa fille, Sauve :624-627) ;
///     les cles etrangeres de RIG_DEV (NO ACTION, lues le 03/12/2026) refusent la suppression d'un beneficiaire cite par une divergence
///     (DIVERGENCE_DETAIL) ou par son historique (BENEFICIAIRE_EFFECTIF_HISTO) : la V3 le refuse avant d'ecrire, au champ, sans rien
///     ecrire -- RIG v2 y echouait sur la contrainte.
/// LE KBIS XML APRES UN AJOUT OU UNE SUPPRESSION (lot 18 du plan-0b5d53ce, 04/12/2026) : le geste pose, DANS SA TRANSACTION, dans la file
/// de la V3 (rec.FileMessageBatch, MessagesBatchV2.PosterKbisAsync) le message « Regeneration KBIS de <id> » de RIG v2 : programme
/// KBisXML2PDF, parametres CodeGreffe, IdDossier (identifiant V2, BENEF_ID_DSRCS), travail=KBIS, sans demande ni forcage -- ce que RIG v2
/// envoie pour un Kbis (DossierRCS.GenererKBisXml, DossierRCS.cs:2838-2852). Le relais MessagesBatchV2.TransfererAsync le recopie dans
/// COMMUN_RIG.dbo.AMIMESSAGE, et KBisXML2PDF appelle MiseAjourKBisXml(demande, FORCE) (KBisXML2PDF.cs:474-480), l'appel que RIG v2 fait lui-meme
/// apres la liste (ETP_LIST_BE.cs:57-63 -> DossierRCS.MiseAjourKBisXml(), sans demande ni forcage). Le Kbis recompose est le meme ; seul le
/// moment change : le service le fait apres le geste, et non dans le processus. La V3 ne compose pas le Kbis (elle compose ses extraits a la
/// demande : EcritureActes.cs:23-24).
/// PREMISSE VERIFIEE : RIG v2 n'envoie ce message de regeneration qu'a PROC_RSURV.cs:203, PROC_ROFSURV.cs:555 et au batch ULT
/// (ULT_3MAJKBIS.cs:19) ; l'ajout et la suppression d'un beneficiaire passent par MiseAjourKBisXml, directement (ETP_LIST_BE).
/// POINT OUVERT, non verifie : la MODIFICATION d'un beneficiaire (EditBe) ne pose aucun message ; RIG v2 recompose-t-il le Kbis apres
/// une modification ? ETP_LIST_BE.DoAfterSauveAfterOperation ne le dit pas a lui seul. Le message de ce geste le dit (KbisNonRecompose).
/// RIG v2 a une AUTRE VOIE, non verifiee : EdiKbisXmlRegenEdiSortant (Edi\DLL\EdiMetier\EdiKbisXml\EdiKbisXmlRegenEdiSortant.cs:24,
/// :92-103) recompose le Kbis XML des dossiers que rend une requete rangee dans son parametrage (EDISOR_SQL_DATARIG_EXTRAIRE), absente
/// du code source et rangee dans la base EDI, que ce lot n'a pas pu lire (refusee comme base de production). Si cette requete retient
/// les dossiers dont les beneficiaires ont change, la recopie des tables v2.* suffit a declencher la recomposition : a verifier dans la
/// base EDI avant de construire la file ci-dessus.
///
/// LES DEUX AUTRES SECTIONS DE LA FICHE, ET POURQUOI ELLES NE S'ENREGISTRENT PAS :
///   - « Modalités de contrôle » : RIG v2 la saisit (OPE_MODALITES_CONTROLE, table BEN_EFFEC_MODAL_CTRL), mais son masque
///     n'a aucun champ fixe : il est construit en code selon le type de declaration du dossier -- societe, GIE ou association,
///     placement collectif, ou rien (OPE_MODALITES_CONTROLE.cs:131-193 ; proc_be.md:526-544), une vingtaine de pourcentages
///     et de cases BENMC_* differents. Le descripteur la porte en sous-liste (Champ.Tableau), et une sous-liste se LIT dans
///     une Fiche sans s'y saisir (FicheEcran.cs, ChampFiche.Lignes ; FormeFiche.tsx n'envoie jamais un Tableau). La brancher
///     demande un champ par colonne BENMC_* de chaque masque : un descripteur a trois variantes que la forme Fiche n'a pas ;
///   - « Acte déposé » : RIG v2 n'y ecrit rien. Les deux boutons ne font que montrer : VisualiserActeBe ouvre l'acte depose
///     dans VidiGED (GED externe), VisualiserJsonDibe reaffiche le JSON brut du service DIBE garde dans la demande
///     (PROC_BE.cs:217-238 ; proc_be.md:367-377). Aucun geste a brancher.
/// </summary>
internal sealed class EcrivainBeneficiairesDossier : IEcrivainEcran
{
    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur) : le lecteur le relit pour l'etat.</summary>
    internal const string NomEcran = "Beneficiaires d'un dossier";

    public string Procedure => "PROC_BE";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les gestes nommes de la fiche (le descripteur PROC_BE, ModifierAffaire.cs), au mot pres.</summary>
    internal const string Ajouter = "Ajouter un bénéficiaire", Supprimer = "Supprimer le bénéficiaire";

    /// <summary>Ce que le message d'un ajout ou d'une suppression dit du Kbis XML : le message de recomposition est mis en file (la file de la
    /// V3, MessagesBatchV2 ; le service KBisXML2PDF de RIG v2 le reprend une fois transmis, lot 18 du plan-0b5d53ce). Pas une recomposition faite.</summary>
    internal const string KbisEnFile = "le Kbis XML du dossier est mis en file de recomposition (service KBisXML2PDF de RIG v2, message posé dans la file de la V3)";

    /// <summary>Ce que le message d'une modification dit du Kbis XML : ce geste ne le recompose pas (voir l'en-tete, point ouvert).</summary>
    internal const string KbisNonRecompose = "le Kbis XML n'est pas recomposé par ce geste";

    /// <summary>Les champs ecrits : leur colonne de v2.BENEFICIAIRE_EFFECTIF, sa taille dans RIG_DEV, et s'il est obligatoire.</summary>
    private static readonly (string Champ, string Colonne, int Taille, bool Obligatoire)[] Colonnes =
    [
        (ChampCivilite, "BENEF_CIVILITE", 10, false), (ChampPatronyme, "BENEF_PATRONYME", 100, true),
        (ChampPrenoms, "BENEF_PRENOM_ETAT_CIVIL", 100, true), (ChampNomUsage, "BENEF_NOM_USAGE", 100, false),
        (ChampNaissance, "BENEF_DATE_NAISSANCE", 0, true), (ChampDepartement, "BENEF_DEPARTEMENT_NAISS", 3, false),
        (ChampPays, "BENEF_PAYS", 50, true), (ChampLieu, "BENEF_LIEU_NAISSANCE", 50, true), (ChampNationalite, "BENEF_NATIONALITE", 50, false),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. Le beneficiaire, verrouille en ecriture jusqu'a la fin de la transaction ; les champs de l'identite.
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireBeneficiaireAsync(geste.Base, geste.Transaction, n, ct) is not { } b)
            return IssueGeste.Refuser($"Bénéficiaire introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        if (geste.Demande.Nom == Supprimer) return await SupprimerAsync(geste, b, ct);
        if (geste.Demande.Nom is { Length: > 0 } nom && nom != Ajouter)
            return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ajout = geste.Demande.Nom == Ajouter;
        var saisis = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            var colonne = Colonnes.FirstOrDefault(c => GesteEcran.Cle(SectionIdentite, c.Champ) == cle);
            if (colonne.Champ is null)
                return IssueGeste.Refuser(cle == GesteEcran.Cle(SectionIdentite, ChampAdresse)
                    ? "L'adresse d'un bénéficiaire se choisit dans la recherche d'adresse de RIG v2, que la V3 n'a pas encore : elle ne se modifie pas dans la fiche."
                    : $"« {cle} » ne se modifie pas dans l'identité d'un bénéficiaire de RIG v2.");
            saisis[colonne.Champ] = valeur.Trim();
        }
        // En ajout, l'identite part VIDE (Beneficiaire_Effectif.CreateBeneficiaire_Effectif) : seul ce qui est saisi compte, et chaque
        // obligatoire est controle (le pays vide s'ouvre sur la France, OPE_IDENTITE.cs:62-64).
        var valeurs = ajout ? ChampsIdentite.ToDictionary(c => c, c => c == ChampPays ? "FRA" : "", StringComparer.Ordinal)
                            : new Dictionary<string, string>(b.Valeurs, StringComparer.Ordinal);
        foreach (var (champ, valeur) in saisis) valeurs[champ] = valeur;
        if (ajout && !saisis.ContainsKey(ChampPays)) saisis[ChampPays] = "FRA";

        // 2. et 5. Obligatoires, tailles, date.
        var fautifs = new List<ChampEnErreur>();
        foreach (var (champ, _, taille, obligatoire) in Colonnes.Where(c => ajout || saisis.ContainsKey(c.Champ)))
        {
            var v = valeurs[champ];
            if (obligatoire && v.Length == 0) fautifs.Add(Rouge(champ, $"« {champ} » est obligatoire."));
            else if (taille > 0 && v.Length > taille) fautifs.Add(Rouge(champ, $"« {champ} » : {taille} caractères au plus ({v.Length} saisis)."));
            else if (champ == ChampNaissance && v.Length > 0 && !DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                fautifs.Add(Rouge(champ, $"« {champ} » : date illisible ({v})."));
        }
        if (fautifs.Count > 0) return IssueGeste.Refuser([.. fautifs]);

        // 3. La commune de naissance, retrouvee comme la liste de RIG v2 ; saisie, elle prend son nom de la table et remplit le
        //    departement non saisi (OPE_IDENTITE.cs:118-121, :132-139).
        var commune = valeurs[ChampPays] == "FRA" && valeurs[ChampLieu].Length > 0
            ? await CommuneAsync(geste, valeurs[ChampLieu], valeurs[ChampDepartement], ct) : null;
        if (commune is { } saisie && saisis.ContainsKey(ChampLieu))
        {
            saisis[ChampLieu] = valeurs[ChampLieu] = saisie.Nom;
            if (!saisis.ContainsKey(ChampDepartement)) saisis[ChampDepartement] = valeurs[ChampDepartement] = saisie.Departement;
        }

        // 4. DoVerifier (OPE_IDENTITE.cs:71-93), sur les valeurs saisies.
        if (valeurs[ChampPays] == "FRA" && valeurs[ChampDepartement].Length == 0)
            return IssueGeste.Refuser(Rouge(ChampDepartement, "La saisie du département est obligatoire quand le pays de naissance est France."));
        if (commune is { } retrouvee && valeurs[ChampDepartement].Length > 0 && retrouvee.Departement != valeurs[ChampDepartement])
            return IssueGeste.Refuser(Rouge(ChampDepartement, $"Le département {valeurs[ChampDepartement]} n'est pas compatible avec la commune {retrouvee.Nom}."));
        if (valeurs[ChampPays] is { Length: > 0 } pays && pays != "FRA" && valeurs[ChampDepartement].Length > 0)
            return IssueGeste.Refuser(Rouge(ChampDepartement, "Le département ne doit pas être renseigné quand le pays de naissance n'est pas France."));

        var changes = saisis.Where(s => ajout ? s.Value.Length > 0 : b.Valeurs[s.Key] != s.Value).ToDictionary(s => s.Key, s => s.Value, StringComparer.Ordinal);
        if (changes.Count == 0) return IssueGeste.Refuser($"Aucun champ n'est modifié : le bénéficiaire {b.Nom} garde ses valeurs.");

        // 6. La nationalite changee, dans la liste de la V2.
        if (changes.GetValueOrDefault(ChampNationalite) is { Length: > 0 } nationalite
            && !await UtilisableEnSaisieAsync(geste, "v2.NATIONALITE", "R_NATIONALIT", nationalite, ct))
            return IssueGeste.Refuser(Rouge(ChampNationalite, $"« {ChampNationalite} » : « {nationalite} » n'est pas dans la liste des nationalités utilisables du greffe."));
        if (ajout) return await AjouterAsync(geste, b, changes, valeurs, ct);

        var affectations = new List<string>();
        var parametres = new List<SqlParameter> { new("@id", n) };
        // Le pays affiche « FRA » quand la base est vide : la V2 l'enregistre (OPE_IDENTITE.cs:62-64), la V3 aussi. fix-ok: relu
        // le 26/11/2026 -- le premier jet posait toujours ce CASE puis le retirait par position quand le pays changeait ; il ne
        // se pose plus que si le pays n'est pas saisi (meme ecriture, sans dependre de l'ordre de la liste).
        if (!changes.ContainsKey(ChampPays)) affectations.Add("BENEF_PAYS = CASE WHEN ISNULL(BENEF_PAYS, '') = '' THEN 'FRA' ELSE BENEF_PAYS END");
        foreach (var (champ, colonne, _, _) in Colonnes.Where(c => changes.ContainsKey(c.Champ)))
        {
            affectations.Add($"{colonne} = @{colonne}");
            var v = changes[champ];
            object valeur = v.Length == 0 ? DBNull.Value
                : champ == ChampNaissance ? DateTime.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture) : v;
            parametres.Add(new SqlParameter($"@{colonne}", valeur));
        }
        var touchees = await geste.EcrireAsync($"UPDATE v2.BENEFICIAIRE_EFFECTIF SET {string.Join(", ", affectations)} WHERE BENEF_ID_BENEF = @id",
                                               ct, [.. parametres]);
        if (touchees != 1) throw new InvalidOperationException($"Beneficiaire {n} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");

        var nomBe = Titre(valeurs[ChampPatronyme], valeurs[ChampPrenoms], null);
        var demande = await DemandeBeAsync(geste, b, "Modification bénéficiaire effectif", ct);
        if (demande.Trace is null) return IssueGeste.Refuser(demande.Refus!);
        return IssueGeste.Ecrit($"Bénéficiaire {nomBe} du dossier {b.Dossier} enregistré dans la base du greffe : " +
                                $"{string.Join(", ", Colonnes.Where(c => changes.ContainsKey(c.Champ)).Select(c => $"« {c.Champ} »"))} ; " +
                                $"demande BE validée ; {KbisNonRecompose}.",
            [id], new TraceGeste("dossier", $"le bénéficiaire effectif {nomBe} du dossier {b.Dossier}", id, "a modifie",
                changes.Keys.ToDictionary(c => c, c => b.Valeurs[c]), changes), demande.Trace);
    }

    /// <summary>Le champ <paramref name="champ"/> de l'identite, en rouge avec <paramref name="message"/>.</summary>
    private static ChampEnErreur Rouge(string champ, string message) => IssueGeste.Champ(SectionIdentite, champ, message);

    /// <summary>
    /// AddBe (OPE_BE.DoSauve, OPE_BE.cs:150-157) : un beneficiaire neuf du dossier de <paramref name="ouvert"/>, l'identite saisie
    /// (<paramref name="changes"/>, controlee), type de modification « N », non supprime, cree et effectif du jour ; la demande BE
    /// « Ajout bénéficiaire effectif ».
    /// </summary>
    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, BeneficiaireLu ouvert, Dictionary<string, string> changes,
        Dictionary<string, string> valeurs, CancellationToken ct)
    {
        int idDossier;
        object? adresse;
        var avecAdresse = await DemandeClotureeV2.ColonneAsync(geste, "v2.BENEFICIAIRE_EFFECTIF", "BENEF_ID_ADRBS", ct);
        await using (var r = await geste.LireAsync($"SELECT BENEF_ID_DSRCS, {(avecAdresse ? "BENEF_ID_ADRBS" : "NULL")} FROM v2.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_BENEF = @id", ct,
                         new SqlParameter("@id", ouvert.Id)))
        {
            await r.ReadAsync(ct);
            idDossier = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            adresse = r.IsDBNull(1) ? null : r.GetValue(1);
        }
        var colonnes = new Dictionary<string, object?>
        {
            ["BENEF_ID_DSRCS"] = idDossier, ["BENEF_TYPE_MODIF_BE"] = "N", ["BENEF_SUPPRIME"] = false,
            ["BENEF_CREATE_DATE"] = geste.Maintenant, ["BENEF_DATE_EFFET"] = geste.Maintenant,
            // L'adresse (BENEF_ID_ADRBS, NOT NULL dans RIG_DEV) : RIG v2 la prend dans sa recherche d'adresse (Ult_Adresse, une ADRESSE_BASE
            // partagee, Ult_Adresse.cs:283-301), absente de la V3 ; le beneficiaire ajoute partage celle du beneficiaire ouvert (message).
            ["BENEF_ID_ADRBS"] = adresse,
        };
        foreach (var (champ, colonne, _, _) in Colonnes)
            colonnes[colonne] = valeurs[champ].Length == 0 ? null
                : champ == ChampNaissance ? DateTime.ParseExact(valeurs[champ], "yyyy-MM-dd", CultureInfo.InvariantCulture) : valeurs[champ];
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.BENEFICIAIRE_EFFECTIF", ct);
        var id = await geste.InsererAsync("v2.BENEFICIAIRE_EFFECTIF", "BENEF_ID_BENEF",
            colonnes.Where(c => presentes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
        var nom = Titre(valeurs[ChampPatronyme], valeurs[ChampPrenoms], null);
        var demande = await DemandeBeAsync(geste, ouvert, "Ajout bénéficiaire effectif", ct);
        if (demande.Trace is null) return IssueGeste.Refuser(demande.Refus!);
        // Le Kbis XML du dossier (lot 18) : son message part avec le geste, ou le geste est refuse (rien n'est ecrit).
        var kbis = await MessagesBatchV2.PosterKbisAsync(geste, idDossier, ct);
        if (kbis is not null) return IssueGeste.Refuser(kbis);
        var texte = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Bénéficiaire {nom} ajouté au dossier {ouvert.Dossier} dans la base du greffe{(adresse is null ? "" : $", à l'adresse de {ouvert.Nom}")} ; demande BE validée ; {KbisEnFile}.",
            [texte], new TraceGeste("dossier", $"le bénéficiaire effectif {nom} du dossier {ouvert.Dossier}", texte, "a cree", null, changes), demande.Trace);
    }

    /// <summary>
    /// ListBe, operation supprimee (OPE_BE.cs:158-160) : le beneficiaire et ses modalites de controle sont SUPPRIMES ; refuse (rien d'ecrit)
    /// s'il est cite par une divergence ou par son historique (cles etrangeres NO ACTION de RIG_DEV) ; la demande BE « Bénéficiaires effectifs ».
    /// </summary>
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, BeneficiaireLu b, CancellationToken ct)
    {
        foreach (var (table, colonne, motif) in new[]
                 {
                     ("v2.DIVERGENCE_DETAIL", "DIVDET_ID_BENEF", "il est cité par un signalement de divergence"),
                     ("v2.BENEFICIAIRE_EFFECTIF_HISTO", "BENEFHI_ID_BENEF", "il a un historique de modifications"),
                 })
        {
            if (!await DemandeClotureeV2.ColonneAsync(geste, table, colonne, ct)) continue;
            await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {colonne} = @id", ct, new SqlParameter("@id", b.Id));
            if (await r.ReadAsync(ct))
                return IssueGeste.Refuser(Rouge(ChampPatronyme, $"Le bénéficiaire {b.Nom} ne peut pas être supprimé : {motif} (la base de RIG v2 le refuse). " +
                                                                "Traitez d'abord la divergence, ou laissez-le partir par une formalité."));
        }
        if (await DemandeClotureeV2.TableAsync(geste, "v2.BEN_EFFEC_MODAL_CTRL", ct))
            await geste.EcrireAsync("DELETE FROM v2.BEN_EFFEC_MODAL_CTRL WHERE BENMC_ID_BENEF = @id", ct, new SqlParameter("@id", b.Id));
        // fix-ok: cause mesuree (ETP_LIST_BE.cs:57-63 et KBisXML2PDF.cs:474-480, lus) : la V3 ne demandait aucune recomposition du Kbis apres
        // une suppression, faute de file dans sa base (rec.FileMessageBatch, migration REC-014) ; son message le disait sans le faire.
        var idDossier = await IdDossierAsync(geste, b.Id, ct);
        var supprimees = await geste.EcrireAsync("DELETE FROM v2.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_BENEF = @id", ct, new SqlParameter("@id", b.Id));
        if (supprimees != 1) throw new InvalidOperationException($"Beneficiaire {b.Id} : {supprimees} ligne(s) supprimee(s) au lieu d'une.");
        var demande = await DemandeBeAsync(geste, b, "Bénéficiaires effectifs", ct);
        if (demande.Trace is null) return IssueGeste.Refuser(demande.Refus!);
        var kbis = await MessagesBatchV2.PosterKbisAsync(geste, idDossier, ct);
        if (kbis is not null) return IssueGeste.Refuser(kbis);
        var texte = b.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Bénéficiaire {b.Nom} supprimé du dossier {b.Dossier} dans la base du greffe ; demande BE validée ; {KbisEnFile}.",
            [texte], new TraceGeste("dossier", $"le bénéficiaire effectif {b.Nom} du dossier {b.Dossier}", texte, "a supprime",
                b.Valeurs.Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value), null), demande.Trace);
    }

    /// <summary>L'identifiant V2 du dossier du beneficiaire (BENEF_ID_DSRCS), lu AVANT sa suppression : le message du Kbis (lot 18) le porte.</summary>
    private static async Task<int> IdDossierAsync(GesteEnCours geste, int idBeneficiaire, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT BENEF_ID_DSRCS FROM v2.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_BENEF = @id", ct,
                                                  new SqlParameter("@id", idBeneficiaire));
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Beneficiaire {idBeneficiaire} introuvable : son dossier n'est pas lu.");
        return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
    }

    /// <summary>La demande BE validee du geste (PROC_BE.cs:147-155) : « <paramref name="prefixe"/> <designation sans civilite> », le dossier
    /// et son numero de gestion. Rend son numero et sa trace, ou le refus de la numerotation.</summary>
    private static async Task<(string? Numero, TraceGeste? Trace, string? Refus)> DemandeBeAsync(GesteEnCours geste, BeneficiaireLu b, string prefixe,
        CancellationToken ct)
    {
        int idDossier;
        string designation, numero;
        await using (var r = await geste.LireAsync("""
            SELECT s.Id, s.NumeroGestion, e.Denomination, e.Patronyme, e.Prenom FROM v2.BENEFICIAIRE_EFFECTIF AS b
            JOIN rec.DossierRcs AS s ON s.Id = b.BENEF_ID_DSRCS LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
            WHERE b.BENEF_ID_BENEF = @id
            UNION ALL SELECT TOP (1) s.Id, s.NumeroGestion, e.Denomination, e.Patronyme, e.Prenom FROM rec.DossierRcs AS s
            LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise WHERE s.NumeroGestion = @numero
            """, ct, new SqlParameter("@id", b.Id), new SqlParameter("@numero", b.Dossier.Replace(" ", "", StringComparison.Ordinal))))
        {
            if (!await r.ReadAsync(ct)) return (null, null, $"Dossier RCS {b.Dossier} introuvable dans la base du greffe.");
            idDossier = r.GetInt32(0);
            numero = FormeLigne.Texte(r, "NumeroGestion");
            // DesignationSansCivilite : la denomination, sinon « patronyme prenom » d'une personne physique.
            var patronyme = FormeLigne.Texte(r, "Patronyme");
            designation = patronyme.Length > 0 ? $"{patronyme} {FormeLigne.Texte(r, "Prenom")}".Trim() : FormeLigne.Texte(r, "Denomination");
        }
        var (demande, refus) = await CreationV2.CreerDemandeAsync(geste, "BE", "V", ct);
        if (demande is null) return (null, null, refus);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = LEFT(@numero, 14), DMND_ID_DSRCS = @dossier WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", $"{prefixe} {designation}"), new SqlParameter("@numero", numero), new SqlParameter("@dossier", idDossier),
            new SqlParameter("@id", demande.Id));
        return (demande.Numero, new TraceGeste("demande", $"la demande {demande.Numero} « {prefixe} {designation} »", EditionsV2.Texte(demande.Id),
            "a cree", null, new { Demande = demande.Numero, Processus = "BE", Etat = "V" }), null);
    }

    /// <summary>Une commune de la table COMMUNE de RIG v2 : son nom (R_COMMUNE_COMMUNE) et son departement.</summary>
    private sealed record Commune(string Nom, string Departement);

    /// <summary>La commune nommee <paramref name="lieu"/>, retrouvee comme ULT_COMBO_COMMUNE_NAISSANCE._GetIdValeurFind (:52-76) ;
    /// null si aucune, ou si les homonymes ne se departagent pas.</summary>
    private static async Task<Commune?> CommuneAsync(GesteEnCours geste, string lieu, string departement, CancellationToken ct)
    {
        var trouvees = new List<(Commune Commune, string CodePostal)>();
        await using (var r = await geste.LireAsync("""
            SELECT R_COMMUNE_COMMUNE, R_COMMUNE_CODE_POSTAL, R_COMMUNE_DEPARTEMENT FROM v2.COMMUNE
            WHERE UPPER(R_COMMUNE_COMMUNE) = UPPER(@nom) ORDER BY R_COMMUNE_ID_COMMN
            """, ct, new SqlParameter("@nom", NomCommune(lieu))))
            while (await r.ReadAsync(ct))
                trouvees.Add((new Commune(FormeLigne.Texte(r, "R_COMMUNE_COMMUNE"), FormeLigne.Texte(r, "R_COMMUNE_DEPARTEMENT")),
                              FormeLigne.Texte(r, "R_COMMUNE_CODE_POSTAL")));
        if (trouvees.Count == 1) return trouvees[0].Commune;
        if (trouvees.Count == 0) return null;
        // Plusieurs : la ville sans arrondissement (MetierAllowVilleSansArrond, OPE_IDENTITE.cs:44 ; :59-64), puis le
        // departement saisi (« #departement » dans le texte de recherche, :67-73).
        if (trouvees.Where(t => t.CodePostal is "69000" or "75000" or "13000").ToList() is [var ville]) return ville.Commune;
        if (departement.Length > 0 && trouvees.Where(t => t.Commune.Departement.StartsWith(departement, StringComparison.Ordinal)).ToList() is [var duDepartement])
            return duDepartement.Commune;
        return null;
    }

    /// <summary>Le nom compare a R_COMMUNE_COMMUNE, ecrit comme RIG v2 l'ecrit (ULT_COMBO_COMMUNE_NAISSANCE.cs:86-88) : sans
    /// accents (AmiString.NoAccentPourCompareSql, :442-456 : lettres et chiffres gardes, le reste en espace), tirets et
    /// apostrophes en espaces.</summary>
    internal static string NomCommune(string lieu)
    {
        var nom = new StringBuilder(lieu.Length);
        foreach (var c in lieu.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is '\u0153' or '\u0152') nom.Append("oe");
            else nom.Append(char.IsAsciiLetterOrDigit(c) || c == '\u00B0' ? char.ToLowerInvariant(c) : ' ');
        }
        return nom.ToString().Trim();
    }

    /// <summary>La valeur <paramref name="valeur"/> est-elle dans la liste de la V2 de <paramref name="table"/>, parmi ses valeurs
    /// utilisables en saisie (Outils.makeSqlStandard, RigComboBoxObjectMoteurCache.cs:69) ? (La nationalite.)
    /// <paramref name="table"/> et <paramref name="prefixe"/> sont des constantes
    /// du code, jamais une saisie.</summary>
    internal static async Task<bool> UtilisableEnSaisieAsync(GesteEnCours geste, string table, string prefixe, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT COUNT(*) AS N FROM {table} WHERE {prefixe}_VALEUR = @valeur AND {prefixe}_UTILISABLE_SAISIE = 1",
                                                  ct, new SqlParameter("@valeur", valeur));
        return await r.ReadAsync(ct) && Convert.ToInt32(r["N"], CultureInfo.InvariantCulture) > 0;
    }
}
