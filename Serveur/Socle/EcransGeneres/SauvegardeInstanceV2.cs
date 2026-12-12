using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUE RIG v2 ECRIT AUTOUR D'UNE INSTANCE CORRIGEE OU TRAITEE, en un seul endroit (lot 16 du plan-0b5d53ce, 04/12/2026 : la demande MJUD
/// et la demande XAFF, objection du juge ; les demandes MJUDS, MPCS, GCONV et MESIN y passent aussi, pour n'en garder qu'une ecriture).
/// Source : D:\RigApplication\Source\Outils\DLL\RigMetier.
///
/// 1. <see cref="SauverAsync"/> -- Instance.Sauve (JUDICIAIRE\Instance.cs:3895-3910), pour une instance corrigee (MJUD, XAFF) :
///    - les colonnes corrigees par l'ecran ;
///    - INSTN_DATE_MAJ_INFOG a maintenant si INSTN_TOP_EXPERIAN ou si la derniere mise a jour date d'un jour ou plus (:3903-3905 ; une
///      date vide est loin dans le passe : DBDateTime nul = DateTime.MinValue) ;
///    - alors, ce que fait le declencheur T_INSTANCE_MAJ_TOP_EXPERIAN de la base du greffe (lu dans RIG_DEV le 04/12/2026 ; la base V3
///      n'a pas de declencheur) : « IF UPDATE (INSTN_DATE_MAJ_INFOG) AND NOT UPDATE(INSTN_TOP_EXPERIAN) » -> INSTN_TOP_EXPERIAN = 0 et
///      AUDNC_TOP_DIFFUSION = 0 sur les audiences des appels de l'instance : l'instance et ses audiences repartent vers Experian et la
///      diffusion. Date inchangee (meme jour), rien : c'est ce que :3901-3902 veut eviter ;
///    - INSTN_NUMERO_SOURCE s'il est vide (AmiSystem.GetGuid : un GUID en majuscules, AmiSystem.cs:481-484) ;
///    - MAJNomInstance (:849-861) : un nom courant vide ou « &lt;Aucune partie saisie - Nom inconnu&gt; » (cNomCourantVIDE, :795) est refait
///      des parties (<see cref="NomDesPartiesAsync"/>) ; un nom present ne change que si les parties changent (RefreshNomInstance,
///      :880-928), ce que ces ecrans ne font pas.
/// 2. <see cref="DemandeInstanceAsync"/> -- la demande VALIDEE du processus sur l'instance (Demande.CreateDemande(idAffaire, nom, indicatif,
///    code), Demande\Demande.cs:535 ; Cloturer(Validee)) : numerotee dans la serie DMD, l'affaire de l'instance, son nom (ci-dessous), son role
///    en numero indicatif, ses numeros, etat V ; ses dossiers 2J = l'instance (Instance.Lock, ISqlLockable.cs:17-19), puis 2P = sa PC,
///    sinon 2R = sa prevention (Instance.DossierDemandeAddSequenceurLie, Instance.cs:4761-4767). Mesure dans RIG_DEV (demandes validees
///    depuis 2025) : MJUD 15 964, toutes avec 2J, arrivee et categorie ; 7 238 des 7 257 sur une instance a PC ont 2P ; numeros
///    = « role repertoire » (8 678 sur 8 678 sans PC, 7 255 sur 7 257 avec : PROC_MJUD.cs:129-130 les pose ainsi, sans la PC).
///    XAFF : 2 100, toutes avec 2J, 553 des 567 a PC avec 2P.
///    LE NOM DE LA DEMANDE depend du processus (<see cref="NomDemande"/>, mesure dans RIG_DEV le 04/12/2026, demandes validees depuis 2025,
///    nom de la demande compare au nom courant de l'instance et a « 1er demandeur # 1er defendeur ») :
///    - MJUD : le nom DES PARTIES. ETP_INFO_DEMANDE (Rig_Etape_Demande\ETP_INFO_DEMANDE\ETP_INFO_DEMANDE.cs:40-42 et :61-62) lui donne
///      Instance.NomDemande = GetNomCourantInstance() (Instance.cs:440-442 et :864-878), calcule des parties, pas la colonne
///      INSTN_NOM_COURANT. Sur une instance a PC, ou les deux different : 6 638 demandes au nom des parties seul, 11 au nom courant seul
///      (D2608301504 « SIE GRENOBLE CHARTREUSE # OVALE TP », nom courant « SIE GRENOBLE CHARTREUSE ») ;
///    - XAFF, MJUDS, MPCS : le nom COURANT. XAFF : 27 au nom courant seul, aucune au nom des parties seul, hors postes de developpement
///      (D2632800135 « SITA#MCA DE ANDRADE », le nom courant saisi, quand les parties donnent « SITA # MCA DE ANDRADE ») ; MJUDS : 126
///      contre 0 ; MPCS : 2 contre 0. Le chemin de PROC_XAFF qui garde le nom courant n'est pas localise dans la source ; la V3 suit la
///      base.
/// 3. <see cref="ValiderAsync"/> -- ce qui accompagne toute demande validee : DMND_DATE_VALIDATION (le declencheur T_DEMANDE_VALIDATION_INS
///    de RIG_DEV la pose a l'insertion d'une demande « V », la base V3 n'en a pas), l'agent (DMND_ID_UTLST, Demande.Sauve,
///    Demande\Demande.cs:605-607 : D2633000157 de RIG_DEV porte 159), puis l'arrivee AUT, la categorie et la ligne du rapport
///    general (CreationV2.EnregistrerDemandeAsync). RIG_DEV, demandes validees de 2026 : MJUD 3 030, MJUDS 1 647, MPCS 753, GCONV 188,
///    MESIN 49 -- toutes avec arrivee, date de validation et ligne du rapport ; categorie pour MJUD, XAFF et MESIN (les trois autres n'ont
///    pas de type de demande, ce que EnregistrerDemandeAsync suit).
/// Une colonne ou une table que la base n'a pas (base de banc partielle) n'est pas ecrite.
/// </summary>
// fix-ok: fichier neuf (lot 16, plan-0b5d53ce, 04/12/2026), pas un correctif a l'aveugle -- cause mesuree : les bancs creent v2.INSTANCE,
// v2.PARTIE et les tables de PC en partie (tests\EcransGeneresBaseCheck\Jeux\PROC_MJUD.sql:11, une table de trois colonnes completee
// jeu par jeu) : les lectures de l'instance, de ses parties et de sa procedure suivent les colonnes presentes.
// fix-ok: nom de la demande MJUD (objection du juge, 04/12/2026) -- cause mesuree : DemandeInstanceAsync lisait INSTN_NOM_COURANT pour
// tous les processus ; RIG v2 nomme la demande MJUD par Instance.NomDemande (nom des parties), voir l'en-tete ; banc PROC_MJUD.gestes
// bloc 8 rouge (lu « ALPHA BANC c/ BETA BANC ») puis vert.
internal static class SauvegardeInstanceV2
{
    /// <summary>Le nom courant d'une instance sans partie (Instance.cNomCourantVIDE, Instance.cs:795).</summary>
    internal const string NomCourantVide = "<Aucune partie saisie - Nom inconnu>";

    /// <summary>D'ou vient le nom d'une demande d'instance (voir l'en-tete, 2).</summary>
    internal enum NomDemande
    {
        /// <summary>INSTN_NOM_COURANT, tel qu'il est apres la sauvegarde (XAFF, MJUDS, MPCS).</summary>
        NomCourant,
        /// <summary>Instance.NomDemande : 1er demandeur # 1er defendeur (MJUD, ETP_INFO_DEMANDE).</summary>
        Parties,
    }

    /// <summary>Ce que la sauvegarde a fait en plus des colonnes de l'ecran.</summary>
    internal sealed record Sauvegarde(bool DateInfogreffeMiseAJour, string? NomCourantRefait);

    /// <summary>
    /// Instance.Sauve (voir l'en-tete) : <paramref name="affectations"/> (« COLONNE = @param », parametres dans <paramref name="parametres"/>)
    /// et ce que RIG v2 y ajoute. Leve si l'instance n'est pas mise a jour (une ligne exactement).
    /// </summary>
    internal static async Task<Sauvegarde> SauverAsync(GesteEnCours geste, int idInstance, IReadOnlyList<string> affectations,
                                                       IReadOnlyList<SqlParameter> parametres, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        // « if (TOP_EXPERIAN || (DateTime.Now - INSTN_DATE_MAJ_INFOG).Days != 0) » (Instance.cs:3903) : |ecart| d'un jour ou plus.
        bool majInfog;
        await using (var r = await geste.LireAsync("""
            SELECT CASE WHEN INSTN_TOP_EXPERIAN = 1 OR INSTN_DATE_MAJ_INFOG IS NULL
                             OR ABS(DATEDIFF_BIG(second, INSTN_DATE_MAJ_INFOG, @maintenant)) >= 86400 THEN 1 ELSE 0 END
            FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id
            """, ct, new SqlParameter("@id", idInstance), new SqlParameter("@maintenant", geste.Maintenant)))
            majInfog = await r.ReadAsync(ct) && r.GetInt32(0) == 1;

        var sets = new List<string>(affectations);
        var ps = new List<SqlParameter>(parametres.Select(p => (SqlParameter)((ICloneable)p).Clone()))
        {
            new("@sauve_id", idInstance), new("@sauve_maintenant", geste.Maintenant),
            new("@sauve_guid", Guid.NewGuid().ToString().ToUpperInvariant()),
        };
        if (majInfog)
        {
            sets.Add("INSTN_DATE_MAJ_INFOG = @sauve_maintenant");
            sets.Add("INSTN_TOP_EXPERIAN = 0"); // T_INSTANCE_MAJ_TOP_EXPERIAN
        }
        sets.Add("INSTN_NUMERO_SOURCE = ISNULL(INSTN_NUMERO_SOURCE, @sauve_guid)");
        var touchees = await geste.EcrireAsync($"UPDATE v2.INSTANCE SET {string.Join(", ", sets)} WHERE INSTN_ID_INSTN = @sauve_id", ct, [.. ps]);
        if (touchees != 1) throw new InvalidOperationException($"Instance {idInstance} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");

        // Le reste du declencheur : les audiences des appels de l'instance repartent a la diffusion.
        if (majInfog && (await RelancesRsurv.ColonnesAsync(geste, "v2.AUDIENCE_CABINET", ct)).Contains("AUDNC_TOP_DIFFUSION")
            && (await RelancesRsurv.ColonnesAsync(geste, "v2.APPEL_AFFAIRE", ct)).Count > 0)
            // Sans alias : la garde d'ecriture du socle lit la table ecrite apres UPDATE (v2.* seulement).
            await geste.EcrireAsync("""
                UPDATE v2.AUDIENCE_CABINET SET AUDNC_TOP_DIFFUSION = 0
                WHERE AUDNC_TOP_DIFFUSION <> 0 AND AUDNC_ID_ADNC IN (SELECT APPAF_ID_ADNC FROM v2.APPEL_AFFAIRE WHERE APPAF_ID_INSTN = @id)
                """, ct, new SqlParameter("@id", idInstance));

        // MAJNomInstance : le nom courant vide ou « aucune partie » se refait des parties.
        string? refait = null;
        if (colonnes.Contains("INSTN_NOM_COURANT"))
        {
            string nom;
            await using (var r = await geste.LireAsync("SELECT ISNULL(INSTN_NOM_COURANT, '') FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id", ct,
                             new SqlParameter("@id", idInstance)))
                nom = await r.ReadAsync(ct) ? r.GetString(0) : "";
            if ((nom.Trim().Length == 0 || nom == NomCourantVide) && await NomDesPartiesAsync(geste, idInstance, ct) is { } calcule)
            {
                if (calcule != nom)
                {
                    await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_NOM_COURANT = @n WHERE INSTN_ID_INSTN = @id", ct,
                        new SqlParameter("@n", calcule), new SqlParameter("@id", idInstance));
                    refait = calcule;
                }
            }
        }
        return new Sauvegarde(majInfog, refait);
    }

    /// <summary>
    /// Instance.GetNomCourantInstance (Instance.cs:864-878) : la designation du 1er demandeur et du 1er defendeur, mises en forme par
    /// _GetNomInstance (:931-960, CreationV2.NomCourant). Les parties de ListeParties (:1232-1258) : une qualite et une designation
    /// renseignees, rangees par PRT_NUM_ORDRE. Null si la base (de banc) n'a pas ces colonnes.
    /// </summary>
    internal static async Task<string?> NomDesPartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colPartie = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        if (!colPartie.Contains("PRT_QUALIF_PARTIE") || !colPartie.Contains("PRT_DESIGNATION")) return null;
        var noms = new Dictionary<char, string>();
        var ordre = string.Join(", ", new[] { "PRT_NUM_ORDRE", "PRT_ID_PRT" }.Where(colPartie.Contains).DefaultIfEmpty("PRT_ID_INSTN"));
        await using (var r = await geste.LireAsync($"""
            SELECT LEFT(PRT_QUALIF_PARTIE, 1) AS Q, PRT_DESIGNATION AS D FROM v2.PARTIE
            WHERE PRT_ID_INSTN = @id AND LEFT(PRT_QUALIF_PARTIE, 1) IN ('D', 'F') AND PRT_DESIGNATION IS NOT NULL ORDER BY {ordre}
            """, ct, new SqlParameter("@id", idInstance)))
            while (await r.ReadAsync(ct))
                noms.TryAdd(r.GetString(0)[0], r.GetString(1));
        return CreationV2.NomCourant(noms.GetValueOrDefault('D'), noms.GetValueOrDefault('F'));
    }

    /// <summary>La demande validee ecrite : son id et son numero.</summary>
    internal sealed record DemandeValidee(int Id, string Numero, int? IdAffaire);

    /// <summary>
    /// La demande validee <paramref name="codeProcessus"/> de l'instance <paramref name="idInstance"/> (voir l'en-tete), lue telle qu'elle
    /// est a cet instant (apres <see cref="SauverAsync"/>), nommee selon <paramref name="nom"/>. <paramref name="numerosAvecProcedure"/> : les numeros de
    /// Instance.Demande_LesNumeros (Instance.cs:425-436 : « role repertoire » puis le numero de la PC, sinon de la prevention), que
    /// l'etape de selection pose (OPE_SELECT_ENTITE_JUDICIAIRE.cs:116-117, :177-178) quand le processus ne les fixe pas lui-meme ; faux :
    /// « role repertoire » (PROC_MJUD.cs:130, PROC_MJUDS.cs:993, PROC_MPCS.cs:1031).
    /// </summary>
    internal static async Task<(DemandeValidee? Demande, string? Refus)> DemandeInstanceAsync(GesteEnCours geste, string codeProcessus, int idInstance,
        bool numerosAvecProcedure, NomDemande nom, CancellationToken ct, string etat = "V")
    {
        // Une base de banc partielle n'a pas toutes ces colonnes : une colonne absente se lit vide.
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        string C(string c) => colonnes.Contains(c) ? "i." + c : "NULL";
        string role, rep, nomCourant;
        int? affaire, pc, prevention;
        await using (var r = await geste.LireAsync($"""
            SELECT i.INSTN_NUM_ROLE, {C("INSTN_NUM_REP_GENERAL")} AS Rep, {C("INSTN_NOM_COURANT")} AS Nom, {C("INSTN_ID_AFFRE")} AS Affaire,
                   {C("INSTN_ID_PRCLL")} AS Pc, {C("INSTN_ID_PREVE")} AS Prevention
            FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Instance {idInstance} introuvable pour sa demande {codeProcessus}.");
            int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
            role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
            rep = r["Rep"] is string s ? s.Trim() : "";
            nomCourant = r["Nom"] is string n ? n : "";
            affaire = Id("Affaire");
            pc = Id("Pc");
            prevention = Id("Prevention");
        }
        // Le numero de la PC, sinon de la prevention (ProcedureCollective.Demande_LesNumeros = PRCLL_NUM_PC, :534-538 ;
        // Prevention.Demande_LesNumeros = PREVE_NUM_PRV, :270-274).
        var procedure = "";
        if (numerosAvecProcedure && (pc ?? prevention) is { } idProcedure)
        {
            var (table, colId, colNum) = pc is not null ? ("v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC") : ("v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV");
            var colProcedure = await RelancesRsurv.ColonnesAsync(geste, table, ct);
            if (colProcedure.Contains(colId) && colProcedure.Contains(colNum))
                await using (var r = await geste.LireAsync($"SELECT {colNum} FROM {table} WHERE {colId} = @p", ct, new SqlParameter("@p", idProcedure)))
                    procedure = await r.ReadAsync(ct) && r[0] is string num ? num.Trim() : "";
        }
        // DEMANDE.Sauve retire les blancs des numeros (RigBaseGreffe\GREFFE\DEMANDE.cs:674).
        var numeros = string.Join(" ", role, rep).Trim();
        if (numerosAvecProcedure && procedure.Length > 0) numeros += " " + procedure;
        var dossiers = new List<(string, int)> { (VerrouDemandeV2.SequenceurInstance, idInstance) };
        if (pc is { } idPc) dossiers.Add(("2P", idPc));
        else if (prevention is { } idPrevention) dossiers.Add(("2R", idPrevention));
        var nomDemande = nom == NomDemande.Parties ? await NomDesPartiesAsync(geste, idInstance, ct) ?? nomCourant : nomCourant;
        return await EcrireDemandeAsync(geste, codeProcessus, affaire, nomDemande.Length > 0 ? nomDemande : null, role, numeros, dossiers, ct, etat);
    }

    /// <summary>
    /// Une demande validee <paramref name="codeProcessus"/> : numerotee (DMD), ecrite a l'etat V avec <paramref name="dossiers"/>
    /// (sequenceur, valeur), puis <see cref="ValiderAsync"/>. L'auteur : le nom de l'agent dans DMND_NOM_UTILISATEUR. <paramref name="numeros"/>
    /// vide : DMND_LES_NUMEROS nul, comme une demande creee sans numeros (Demande.CreateDemande(affaire, nom, indicatif, code), Demande.cs:546 ;
    /// la demande RETOURLRAR, EcrivainRetoursLrar, lot 55 du plan-0b5d53ce).
    /// <paramref name="etat"/> (lot 42 du plan-0b5d53ce, 10/12/2026 : extension, « V » par defaut) : « N », la demande MJUD reclamee
    /// (ETP_RECLAM_REFUS, Processus.Reclamer) -- ecrite a cet etat, son arrivee, sa categorie et sa ligne du rapport closes a « N », sans
    /// date de validation.
    /// </summary>
    internal static async Task<(DemandeValidee? Demande, string? Refus)> EcrireDemandeAsync(GesteEnCours geste, string codeProcessus, int? idAffaire,
        string? nom, string indicatif, string numeros, IEnumerable<(string Sequenceur, int Valeur)> dossiers, CancellationToken ct, string etat = "V")
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        var id = await CreationV2.InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND", new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = etat, ["DMND_CODE_PROSS"] = codeProcessus, ["DMND_DATE_CREATION"] = geste.Maintenant,
            ["DMND_EN_COURS"] = false, ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
            // DEMANDE.Sauve retire les blancs du nom (RigBaseGreffe\GREFFE\DEMANDE.cs:655), DMND_NOM_LENGTH = 255.
            ["DMND_NOM"] = nom?.Trim() is not { } n ? null : n.Length <= 255 ? n : n[..255],
            ["DMND_NUM_INDICATIF"] = indicatif, ["DMND_LES_NUMEROS"] = numeros.Length == 0 ? null : numeros.Length <= 128 ? numeros : numeros[..128], ["DMND_ID_AFFRE"] = idAffaire,
        }, ct);
        foreach (var (sequenceur, valeur) in dossiers)
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = id, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = valeur.ToString(CultureInfo.InvariantCulture),
            }, ct);
        var refusValidation = await ValiderAsync(geste, id, codeProcessus, ct, etat);
        return refusValidation is null ? (new DemandeValidee(id, numero, idAffaire), null) : (null, refusValidation);
    }

    /// <summary>
    /// Ce qui accompagne une demande validee que la V3 ecrit (voir l'en-tete, 3) : sa date de validation, son arrivee, sa categorie et sa
    /// ligne du rapport general close a « V ». Rend le refus de la numerotation de l'arrivee (le socle annule alors tout le geste), sinon null.
    /// </summary>
    internal static async Task<string?> ValiderAsync(GesteEnCours geste, int idDemande, string codeProcessus, CancellationToken ct, string etat = "V")
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct);
        if (etat == "V" && colonnes.Contains("DMND_DATE_VALIDATION"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m WHERE DMND_ID_DMND = @d AND DMND_DATE_VALIDATION IS NULL", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", idDemande));
        // L'agent de la demande : Demande.Sauve pose l'utilisateur courant (DMND_ID_UTLST = UTLST_ID_UTLST, Demande\Demande.cs:605-607) ;
        // dans la V3, son identifiant RIG v2 (soc.Compte.IdV2, la lecture de CreationV2.IdV2Async). Sans identifiant RIG v2, rien.
        if (colonnes.Contains("DMND_ID_UTLST"))
        {
            int? idV2;
            await using (var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
                             new SqlParameter("@c", geste.Agent.CompteWindows)))
                idV2 = await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
            if (idV2 is { } agent)
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_UTLST = @u WHERE DMND_ID_DMND = @d AND DMND_ID_UTLST IS NULL", ct,
                    new SqlParameter("@u", agent), new SqlParameter("@d", idDemande));
        }
        var (_, refus) = await CreationV2.EnregistrerDemandeAsync(geste, idDemande, codeProcessus, etat, ct);
        return refus;
    }
}
