using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Demandes FNIG » (PROC_FNIG) : « Désactiver » une demande envoyée et « Renvoyer la demande à l'identique » une demande en
/// erreur. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurDemandesFnig.cs (Id = la demande, CFNIG_ID_CFNIG). Plan « RIG v3
/// 100 % fonctionnel », lot 16, 27/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\EtapeJudiciaire\Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_FNIG\
/// EDITION\OPE_EDITION.cs, la barre de l'edition (InitToolBar, l. 86-111 : « Désactiver », « Renvoyer la demande à l'identique »).
///   « Désactiver » (_Desactiver l. 325-328, puis VALIDER -> _Enregistrer l. 214-255) : la demande affichee devient de type
///     Desactivation EN MEMOIRE, et l'enregistrement en CREE UNE AUTRE (l. 236-246) : CasierJudiciaireFnig.Copie de la demande (toutes
///     ses colonnes sauf l'identifiant : le constructeur de copie, RigBaseGreffe\GREFFE\CASIER_JUDICIAIRE_FNIG.cs:465-472), puis
///     l'utilisateur COURANT (CFNIG_UTILISATEUR = NomUtilisateurFnig, « <login> : <nom> <prenom> », RigMetier\Habilitation\
///     Utilisateur.cs:121 ; CFNIG_ID_UTLST), sans date d'envoi, a envoyer (AEnvoyer), erreur vide, creee maintenant. La demande
///     d'origine n'est pas reecrite. Les entreprises ne suivent pas : Copie ne recopie que les colonnes de la demande, et Sauve
///     n'enregistre que la liste d'entreprises chargee dans l'objet neuf, vide (CasierJudiciaireFnig.cs:324-341). Le mode
///     Desactivation ouvre un seul champ, « Raison annulation » (OPE_EDITION_JUGEMENT.cs:126-138, Designer l. 99,
///     CFNIG_RAISON_ANNULATION, l. 268), saisi a cote de la liste ; sans saisie, la copie garde celle de la demande.
///   « Renvoyer la demande à l'identique » (_RenvoyerIdentique, l. 257-266) : la demande en erreur repasse a envoyer (AEnvoyer),
///     CFNIG_ERREUR_ENVOI_FNIG a NULL, et rien d'autre.
/// L'ENVOI au FNIG : ni l'un ni l'autre n'appelle le FNIG (proc_fnig.md, « Effet fonctionnel cle ») ; le traitement de fond de RIG v2
/// exporte les demandes « AEnvoyer ». La V3 n'appelle rien (partie externe, simulee : le message le dit) ; elle ecrit l'etat V2.
/// CONTROLES, avant toute ecriture :
///   1. au moins une demande cochee ;
///   2. la demande existe dans la base du greffe ;
///   3. l'etat qui allume le bouton (_ChangerActivationBouttons, l. 296-305) : « Désactiver » si la demande est envoyee et n'est pas
///      deja une desactivation (EstDesactivationPossible, l. 46-51) ; « Renvoyer » si elle est en erreur (EstCasierFnigEnErreur,
///      l. 56-58). Le bouton est grise sinon : messages sans source V2 ;
///   4. Processus.Verifier (l. 215, 259), pour la partie que la demande enregistree porte : les dates du jugement
///      (OPE_EDITION_JUGEMENT.DoVerifier, l. 210-233), messages AU MOT PRES -- debut d'interdiction avant le jugement ; debut apres la
///      fin, quand la fin est affichee (une demande rattachee a un casier du greffe, l. 99) ; jugement avant la naissance.
///   5. la duree d'interdiction d'une demande saisie a la main (DureeObligatoire, l. 211-212, recalculee comme RIG v2 l. 276-280).
/// LA CONFIRMATION : « Désactiver » passe par le VALIDER de l'edition, que RIG v2 fait confirmer (« Êtes vous sur de vouloir envoyer la
/// demande au FNIG? », OPE_EDITION_JUGEMENT.cs:119) : la question est celle du descripteur (FonctionsRetrouvees.cs, Confirmations), posee
/// par l'ecran avant l'envoi. « Renvoyer » ne la pose pas (_RenvoyerIdentique, l. 257-266, sans VALIDER).
/// « MODIFIER » PUIS « VALIDER » (lot 55 du plan-0b5d53ce, 12/12/2026) : le bouton MODIFIER (InitToolBar, l. 102-105 : « Modifier une
///   demande FNIG d'une autre juridiction ») n'est actif que pour une demande ENVOYEE ou EN ERREUR qui n'est pas une desactivation
///   (EstModificationPossible, l. 35-42) ; _Modifier (l. 315-320) passe une demande envoyee en type Modification et ouvre les champs ;
///   le VALIDER, apres la question de RIG v2, l'enregistre (_Enregistrer, l. 214-235 et 247-251) : Processus.Verifier, l'utilisateur
///   choisi (Utilisateur.GetUtilisateurByName du combo « Utilisateur à l'origine de la demande », NomUtilisateurFnig et son id), puis la
///   MEME demande a envoyer (AEnvoyer), son erreur videe -- pas de copie, contrairement a la desactivation. Les champs que le mode
///   Modification ouvre (ChangeVisibiliteTypeDemande des sous-formulaires) : l'utilisateur, la juridiction d'une demande saisie a la main
///   (OPE_EDITION_DEMANDE.cs:48-64) ; le type de sanction, le jugement, la sanction, le debut, la fin pour une demande rattachee a un casier
///   du greffe, la duree pour une demande saisie a la main (OPE_EDITION_JUGEMENT.cs:97-125 ; la fin s'y recalcule du debut et de la
///   duree, _RensignerDateFin :308-312, la duree bornee a 0..9999, :164-171) ; la personne, seulement pour une demande saisie a la main
///   (OPE_EDITION_PERSONNE.cs:96-109). Dans la V3, « Modifier » est un geste de la liste : les champs saisis remplacent ceux de la demande
///   (vide : inchange), et la confirmation de l'ecran est la question du VALIDER. Controles avant toute ecriture, champ par champ en
///   rouge : un champ que la demande n'ouvre pas, une date ou un type illisible, un champ exige vide (MetierObligatoire des Designer :
///   utilisateur, juridiction, type, jugement, sanction, debut, fin ; nom, prenom et naissance d'une personne saisie a la main), puis
///   DoVerifier (ci-dessus, point 4) sur les valeurs modifiees.
/// NON REPRIS (nommes) : les champs obligatoires des sous-formulaires de Processus.Verifier (personne, entreprises) pour « Désactiver »
///   et « Renvoyer » : la demande a ete verifiee a son enregistrement et ces gestes n'en changent aucun ; en modification, la civilite,
///   le pays de naissance, l'adresse et les entreprises de la personne, et l'evenement de procedure collective a relier (une sous-liste) ;
///   la nouvelle demande (une Saisie de l'edition, pas un geste de la liste).
/// Traces : famille « demande », la demande FNIG en mots, son id, « a cree » (la desactivation) ou « a modifie » (le renvoi).
/// </summary>
internal sealed class EcrivainDemandesFnig : IEcrivainEcran
{
    public string Procedure => "PROC_FNIG";
    public string Ecran => "Demandes FNIG";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes et la saisie du descripteur, au mot pres (InitToolBar, l. 102, 107 ; Designer de OPE_EDITION_JUGEMENT, l. 99).</summary>
    internal const string Desactiver = "Désactiver", Renvoyer = "Renvoyer la demande à l'identique", RaisonAnnulation = "Raison annulation";

    /// <summary>« Modifier » (InitToolBar, l. 102) et les champs que le mode Modification ouvre, aux titres des Designer de RIG v2
    /// (OPE_EDITION_DEMANDE.Designer.cs:94, :171 ; OPE_EDITION_JUGEMENT.Designer.cs:109-187).</summary>
    internal const string Modifier = "Modifier", ChampUtilisateur = "Utilisateur à l'origine de la demande",
        ChampJuridiction = "Juridiction ayant prononcé la mesure", ChampType = "Type de Sanction", ChampJugement = "Jugement", ChampSanction = "Sanction",
        ChampDebut = "Début de Sanction", ChampFin = "Fin de Sanction", ChampDuree = "Durée de Sanction (En année)";

    /// <summary>Les champs de la personne, ouverts pour une demande saisie a la main (OPE_EDITION_PERSONNE.Designer.cs:116-165 ; :103), et
    /// leurs colonnes (_RemplirFormulaire, OPE_EDITION_PERSONNE.cs:188-196) ; Exige : MetierObligatoire.</summary>
    private static readonly (string Champ, string Colonne, bool Date, bool Exige)[] ChampsPersonne =
    [
        ("Nom", "Patronyme", false, true), ("Nom d'usage", "NomUsage", false, false), ("Prénom", "Prenoms", false, true),
        ("Date de naissance", "DateNaissance", true, true), ("Ville de naissance", "LieuNaissance", false, false),
        ("Nationalité", "Nationalite", false, false),
    ];

    /// <summary>Les types de sanction de la liste (OPE_EDITION_JUGEMENT.cs:77-80).</summary>
    private static readonly Dictionary<string, string> TypesSanction = new(StringComparer.Ordinal) { ["FP"] = "Faillite personnelle", ["IG"] = "Interdiction de gérer" };

    /// <summary>Les messages de OPE_EDITION_JUGEMENT.DoVerifier, au mot pres (l. 216, 222, 228).</summary>
    internal const string DebutAvantJugement = "La date de début d'interdiction ne peut pas être inférieur à la date du jugement",
        DebutApresFin = "La date de début d'interdiction ne peut pas être supérieur à la date de fin d'interdiction",
        JugementAvantNaissance = "La date du jugement ne peut pas être supérieur à la date de naissance";

    /// <summary>« Durée d'interdiction » obligatoire (l. 211-212 : ErreurValidation « Champ obligatoire » du champ « Durée d'interdiction »).
    /// Le champ n'est montre que pour une demande SAISIE A LA MAIN, d'une autre juridiction (ChangeVisibiliteTypeDemande, l. 100 :
    /// estSaisieManuelle, l'inverse de RattacheeCasier) ; il ne se stocke pas : RIG v2 le recalcule a l'ouverture, annee de fin moins annee
    /// de debut quand les deux dates sont posees, sinon 0 (_RemplirFormulaire, l. 276-280), et le grise en desactivation (l. 136). Une telle
    /// demande sans duree ne se desactive ni ne se renvoie dans RIG v2 : la V3 la refuse avec ce message.</summary>
    internal const string DureeObligatoire = "Durée d'interdiction : Champ obligatoire";

    /// <summary>Le message de DoVerifier qui refuse la demande <paramref name="d"/>, null si elle passe (l. 210-233).</summary>
    private static string? Refus(Demande d)
    {
        var duree = d.Debut is { } du && d.Fin is { } au ? au.Year - du.Year : 0;
        if (!d.RattacheeCasier && duree <= 0) return DureeObligatoire;
        if (d.Debut is { } debut && d.Jugement is { } jugement && debut < jugement) return DebutAvantJugement;
        if (d.RattacheeCasier && d.Debut is { } debut2 && d.Fin is { } fin && debut2 > fin) return DebutApresFin;
        if (d.Naissance is { } naissance && d.Jugement is { } jugement2 && naissance > jugement2) return JugementAvantNaissance;
        return null;
    }

    /// <summary>Ce que rcs.InterdictionGererNommee tient de l'identite : le nom de la personne.</summary>
    private static readonly string[] Civiles = ["Civilite", "Patronyme", "NomUsage", "Prenoms", "DateNaissance", "LieuNaissance"];

    private sealed record Demande(int Id, string Personne, string Etat, string Type, bool RattacheeCasier,
        DateTime? Jugement, DateTime? Debut, DateTime? Fin, DateTime? Naissance, Dictionary<string, object?> Colonnes);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nomGeste = geste.Demande.Nom;
        if (nomGeste != Desactiver && nomGeste != Renvoyer && nomGeste != Modifier) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nomGeste}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        // 1. Une selection.
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune demande cochée : rien n'est envoyé au FNIG.");

        var demandes = new List<Demande>();
        foreach (var id in ids)
        {
            // 2. La demande existe.
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await LireAsync(geste, n, ct) is not { } d)
                return IssueGeste.Refuser(IssueGeste.Ligne(id, $"Demande FNIG introuvable dans la base du greffe ({id})."));
            // 3. L'etat qui allume le bouton.
            if (nomGeste == Desactiver && (d.Etat != "Envoye" || d.Type == "Desactivation"))
                return IssueGeste.Refuser(IssueGeste.Ligne(id, d.Type == "Desactivation"
                    ? $"La demande n° {d.Id} ({d.Personne}) est déjà une désactivation : RIG v2 ne la désactive pas."
                    : $"La demande n° {d.Id} ({d.Personne}) n'est pas envoyée : RIG v2 ne désactive qu'une demande envoyée au FNIG."));
            if (nomGeste == Renvoyer && d.Etat != "Erreur")
                return IssueGeste.Refuser(IssueGeste.Ligne(id, $"La demande n° {d.Id} ({d.Personne}) n'est pas en erreur : RIG v2 ne renvoie à l'identique qu'une demande en erreur."));
            // EstModificationPossible (l. 35-42) : envoyee ou en erreur, et pas une desactivation.
            if (nomGeste == Modifier && (d.Etat is not ("Envoye" or "Erreur") || d.Type == "Desactivation"))
                return IssueGeste.Refuser(IssueGeste.Ligne(id, d.Type == "Desactivation"
                    ? $"La demande n° {d.Id} ({d.Personne}) est une désactivation : RIG v2 ne la modifie pas."
                    : $"La demande n° {d.Id} ({d.Personne}) n'est ni envoyée ni en erreur : RIG v2 ne modifie qu'une demande envoyée au FNIG ou en erreur."));
            // 4. OPE_EDITION_JUGEMENT.DoVerifier (l. 210-233), dans son ordre : la duree d'une demande saisie a la main, puis les dates du
            //    jugement. Chaque demande refusee en rouge, avec son message (lot 16 du plan-0b5d53ce). « Modifier » le joue sur les valeurs
            //    modifiees (ModifierAsync).
            if (nomGeste != Modifier && Refus(d) is { } motif) return IssueGeste.Refuser(IssueGeste.Ligne(id, motif));
            demandes.Add(d);
        }

        return nomGeste switch
        {
            Desactiver => await DesactiverAsync(geste, demandes, ct),
            Modifier => await ModifierAsync(geste, demandes, ct),
            _ => await RenvoyerAsync(geste, demandes, ct),
        };
    }

    /// <summary>
    /// _Modifier puis _Enregistrer, branche hors desactivation (OPE_EDITION.cs:315-320, :214-235, :247-251) : les champs saisis remplacent
    /// ceux de la demande, controles comme Processus.Verifier ; la demande, du type Modification si elle etait envoyee, repasse a envoyer,
    /// son erreur videe, a l'utilisateur choisi. Voir l'en-tete, « MODIFIER » PUIS « VALIDER ».
    /// </summary>
    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, List<Demande> demandes, CancellationToken ct)
    {
        string Saisi(string champ) => geste.Demande.Valeurs.TryGetValue(champ, out var v) ? v.Trim() : "";
        IssueGeste Rouge(string champ, string message) => IssueGeste.Refuser(new ChampEnErreur(champ, message));
        // Les formats, une fois pour toutes les demandes.
        foreach (var champ in new[] { ChampJugement, ChampDebut, ChampFin }.Concat(ChampsPersonne.Where(p => p.Date).Select(p => p.Champ)))
            if (Saisi(champ) is { Length: > 0 } s && CreationV2.Date(s) is null) return Rouge(champ, "Date invalide");
        if (Saisi(ChampType) is { Length: > 0 } type && !TypesSanction.ContainsKey(type))
            return Rouge(ChampType, $"« {ChampType} » vaut FP (Faillite personnelle) ou IG (Interdiction de gérer) : « {type} » n'en est pas un.");
        int? dureeSaisie = null;
        if (Saisi(ChampDuree) is { Length: > 0 } duree)
        {
            if (!int.TryParse(duree, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return Rouge(ChampDuree, $"« {ChampDuree} » : nombre d'années illisible ({duree}).");
            dureeSaisie = Math.Clamp(n, 0, 9999);                                      // ult_IntDureeInterdiction_ChangementValeur, l. 164-171
        }
        (int Id, string Fnig)? choisi = null;
        if (Saisi(ChampUtilisateur) is { Length: > 0 } login && (choisi = await UtilisateurFnigAsync(geste, "CompteWindows", login, ct)) is null)
            return Rouge(ChampUtilisateur, $"Aucun utilisateur RIG v2 n'a le compte « {login} » dans la base du greffe.");

        var traces = new List<TraceGeste>();
        foreach (var d in demandes)
        {
            var ligne = d.Id.ToString(CultureInfo.InvariantCulture);
            var manuelle = !d.RattacheeCasier;
            // Les champs que la demande n'ouvre pas en modification (ChangeVisibiliteTypeDemande des sous-formulaires).
            string[] fermes = manuelle ? [ChampFin] : [ChampJuridiction, ChampDuree, .. ChampsPersonne.Select(p => p.Champ)];
            if (fermes.FirstOrDefault(c => Saisi(c).Length > 0) is { } ferme)
                return Rouge(ferme, manuelle
                    ? $"La demande n° {d.Id} est saisie à la main (autre juridiction) : RIG v2 n'y montre pas « {ChampFin} », calculée du début et de la durée."
                    : $"La demande n° {d.Id} est rattachée à un casier du greffe : RIG v2 n'y ouvre pas « {ferme} » en modification.");
            var apres = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            void Poser(string colonne, string saisie, bool date)
            {
                if (saisie.Length > 0) apres[colonne] = date ? CreationV2.Date(saisie) : saisie;
            }
            Poser("TypeProhibition", Saisi(ChampType), false);
            Poser("DateJugement", Saisi(ChampJugement), true);
            Poser("Sanction", Saisi(ChampSanction), false);
            Poser("DateDebut", Saisi(ChampDebut), true);
            Poser("DateFin", Saisi(ChampFin), true);
            Poser("Juridiction", Saisi(ChampJuridiction), false);
            foreach (var p in ChampsPersonne) Poser(p.Colonne, Saisi(p.Champ), p.Date);
            object? Valeur(string colonne) => apres.TryGetValue(colonne, out var v) ? v : d.Colonnes.GetValueOrDefault(colonne);
            var debut = Valeur("DateDebut") as DateTime?;
            // Une demande saisie a la main : la duree (sinon celle que RIG v2 recalcule a l'ouverture, l. 276-280), la fin qui en decoule
            // (_RensignerDateFin, l. 308-312).
            if (manuelle)
            {
                var dureeAvant = debut is { } du && d.Fin is { } au ? au.Year - du.Year : 0;
                var dureeApres = dureeSaisie ?? dureeAvant;
                if (debut is { } depuis && dureeApres > 0 && (dureeSaisie is not null || apres.ContainsKey("DateDebut")))
                    apres["DateFin"] = depuis.AddYears(dureeApres);
                if (dureeApres <= 0) return Rouge(ChampDuree, DureeObligatoire);
            }
            // OPE_EDITION_JUGEMENT.DoVerifier (l. 210-233) sur les valeurs modifiees, chaque message sur son champ (ErreurValidation) ; ses
            // controles precedent les champs exiges de l'operation (base.DoVerifier en fin, l. 232).
            var modifiee = d with
            {
                Jugement = Valeur("DateJugement") as DateTime?, Debut = debut, Fin = Valeur("DateFin") as DateTime?,
                Naissance = Valeur("DateNaissance") as DateTime?,
            };
            if (Refus(modifiee) is { } motif)
                return Rouge(motif switch { DebutAvantJugement => ChampDebut, DebutApresFin => ChampFin, JugementAvantNaissance => ChampJugement, _ => ChampDuree }, motif);
            // Les champs exiges (MetierObligatoire), sur la demande modifiee.
            var exiges = new List<(string Champ, string Colonne)> { (ChampType, "TypeProhibition"), (ChampJugement, "DateJugement"),
                (ChampSanction, "Sanction"), (ChampDebut, "DateDebut") };
            if (manuelle) exiges.AddRange([(ChampJuridiction, "Juridiction"), .. ChampsPersonne.Where(p => p.Exige).Select(p => (p.Champ, p.Colonne))]);
            else exiges.Add((ChampFin, "DateFin"));
            if (exiges.FirstOrDefault(e => Valeur(e.Colonne) is null || (Valeur(e.Colonne) is string t && t.Trim().Length == 0)) is { Champ: { } vide })
                return Rouge(vide, CreationV2.Obligatoire(vide));
            // L'utilisateur choisi, sinon celui de la demande (le combo s'ouvre sur lui, OPE_EDITION_DEMANDE.cs:124-136).
            var utilisateur = choisi ?? (d.Colonnes.GetValueOrDefault("IdCompte") is { } idUtlst
                ? await UtilisateurFnigAsync(geste, "Id", Convert.ToInt32(idUtlst, CultureInfo.InvariantCulture), ct) : null);
            if (utilisateur is not { } u) return Rouge(ChampUtilisateur, CreationV2.Obligatoire(ChampUtilisateur));
            apres["Utilisateur"] = u.Fnig;
            apres["IdCompte"] = u.Id;
            if (d.Etat == "Envoye") apres["TypeDemande"] = "Modification";   // _Modifier, l. 316-318
            apres["Etat"] = "AEnvoyer";                                        // l. 248
            // l. 249 : « "" » dans RIG v2, que DBString ecrit NULL (DBObject.cs:165-167 : une chaine vide met la colonne a nul).
            apres["ErreurEnvoi"] = null;
            var colonnes = apres.Keys.ToList();
            // Son nom ne change pas : c'est un nom de plus de la meme personne, que la demande vise desormais (rcs.Identite).
            var ecrites = apres.Where(v => !Civiles.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
            if (apres.Where(v => Civiles.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value) is { Count: > 0 } nom)
                ecrites["IdIdentite"] = await PersonnesRcs.ChangerAsync(geste, (int)d.Colonnes["IdIdentite"]!, nom, ct, courante: null);
            await geste.EcrireAsync($"UPDATE rcs.InterdictionGerer SET {string.Join(", ", ecrites.Keys.Select((c, k) => $"{c} = @p{k}"))} WHERE Id = @id", ct,
                [.. ecrites.Values.Select((v, k) => new SqlParameter($"@p{k}", v ?? DBNull.Value)), new SqlParameter("@id", d.Id)]);
            string Lu(object? v) => v is DateTime t ? t.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "";
            traces.Add(new TraceGeste("demande", $"la demande FNIG n° {ligne} ({d.Personne})", ligne, "a modifie",
                colonnes.ToDictionary(c => c, c => Lu(d.Colonnes.GetValueOrDefault(c))), colonnes.ToDictionary(c => c, c => Lu(apres[c]))));
        }
        return IssueGeste.Ecrit(
            (demandes.Count > 1
                ? $"{demandes.Count} demandes FNIG modifiées, à envoyer : le traitement de fond de RIG v2 les envoie"
                : $"Demande FNIG n° {demandes[0].Id} ({demandes[0].Personne}) modifiée{(demandes[0].Etat == "Envoye" ? " (demande de modification)" : "")}, à envoyer : "
                  + "le traitement de fond de RIG v2 l'envoie") + " au FNIG. Rien n'est envoyé d'ici.",
            [.. demandes.Select(d => d.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>L'utilisateur RIG v2 d'un compte de la V3 (soc.Compte, repris de UTILISATEUR : CompteWindows = UTLST_LOGIN, IdV2 =
    /// UTLST_ID_UTLST) et son NomUtilisateurFnig (Utilisateur.cs:121 : « login : nom prenom ») ; null s'il n'y en a pas.</summary>
    private static async Task<(int Id, string Fnig)?> UtilisateurFnigAsync(GesteEnCours geste, string colonne, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT Id, CompteWindows, Nom, Prenom FROM soc.Compte WHERE {colonne} = @v AND IdV2 IS NOT NULL", ct,
            new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return null;
        return (r.GetInt32(0), $"{FormeLigne.Texte(r, "CompteWindows")} : {FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")}");
    }

    /// <summary>_Enregistrer, branche Desactivation (OPE_EDITION.cs:236-246) : une demande neuve, copie de la demande envoyee.</summary>
    private async Task<IssueGeste> DesactiverAsync(GesteEnCours geste, List<Demande> demandes, CancellationToken ct)
    {
        // L'utilisateur courant de RIG v2 (Utilisateur.GetUtilisateurCourant, l. 237) : le compte de l'agent, repris de UTILISATEUR
        // (Serveur/Recopie/FichesV3.cs:250 : CompteWindows = UTLST_LOGIN, Nom = UTLST_NOM, Prenom = UTLST_PRENOM ; IdV2 = UTLST_ID_UTLST).
        if (await UtilisateurFnigAsync(geste, "CompteWindows", geste.Agent.CompteWindows, ct) is not var (idCompte, utilisateurFnig))
            return IssueGeste.Refuser("Votre compte n'a pas d'utilisateur RIG v2 : la désactivation ne peut pas porter son auteur (CFNIG_UTILISATEUR).");
        var raison = geste.Demande.Valeurs.TryGetValue(RaisonAnnulation, out var saisie) ? saisie.Trim() : "";

        var traces = new List<TraceGeste>();
        var nouvelles = new List<string>();
        foreach (var d in demandes)
        {
            var copie = new Dictionary<string, object?>(d.Colonnes, StringComparer.OrdinalIgnoreCase)
            {
                ["TypeDemande"] = "Desactivation", // _Desactiver, l. 326, avant la copie
                ["Utilisateur"] = utilisateurFnig,        // l. 239
                ["IdCompte"] = idCompte,                      // l. 240
                ["EnvoyeeLe"] = null,                    // l. 241
                ["Etat"] = "AEnvoyer",               // l. 242
                ["ErreurEnvoi"] = null,             // l. 243 : « "" », ecrit NULL par DBString (DBObject.cs:165-167)
                ["CreeLe"] = geste.Maintenant,     // l. 244
            };
            if (raison.Length > 0) copie["RaisonAnnulation"] = raison;
            foreach (var c in Civiles.Append("IdPersonne")) copie.Remove(c);   // son nom est celui de la demande desactivee : la meme identite
            var id = await geste.InsererAsync("rcs.InterdictionGerer", "Id", copie, ct);
            var cle = id.ToString(CultureInfo.InvariantCulture);
            nouvelles.Add(cle);
            traces.Add(new TraceGeste("demande", $"la désactivation FNIG n° {cle} ({d.Personne})", cle, "a cree", null,
                new Dictionary<string, string>
                {
                    ["Demande désactivée"] = d.Id.ToString(CultureInfo.InvariantCulture), ["Type"] = "Desactivation",
                    ["Etat"] = "AEnvoyer (à envoyer au FNIG)", ["Utilisateur FNIG"] = utilisateurFnig,
                    ["Raison annulation"] = raison.Length > 0 ? raison : Texte(d.Colonnes, "RaisonAnnulation"),
                }));
        }
        var premiere = demandes[0];
        return IssueGeste.Ecrit(
            (demandes.Count > 1
                ? $"{demandes.Count} désactivations FNIG créées, à envoyer"
                : $"Désactivation FNIG n° {nouvelles[0]} créée pour {premiere.Personne}, à envoyer") +
            $" : le traitement de fond de RIG v2 {(demandes.Count > 1 ? "les envoie" : "l'envoie")} au FNIG. Rien n'est envoyé d'ici.",
            [.. nouvelles], [.. traces]);
    }

    /// <summary>_RenvoyerIdentique (OPE_EDITION.cs:257-266) : la demande en erreur repasse a envoyer, son erreur effacee.</summary>
    private async Task<IssueGeste> RenvoyerAsync(GesteEnCours geste, List<Demande> demandes, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        foreach (var d in demandes)
        {
            await geste.EcrireAsync("""
                UPDATE rcs.InterdictionGerer SET Etat = 'AEnvoyer', ErreurEnvoi = NULL WHERE Id = @id
                """, ct, new SqlParameter("@id", d.Id));
            traces.Add(new TraceGeste("demande", $"la demande FNIG n° {d.Id} ({d.Personne})", d.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["Etat"] = "Erreur (envoi refusé)", ["Erreur"] = Texte(d.Colonnes, "ErreurEnvoi") },
                new Dictionary<string, string> { ["Etat"] = "AEnvoyer (à envoyer au FNIG)", ["Erreur"] = "" }));
        }
        return IssueGeste.Ecrit(
            (demandes.Count > 1
                ? $"{demandes.Count} demandes FNIG renvoyées à l'identique : à envoyer, leur erreur effacée ; le traitement de fond de RIG v2 les envoie"
                : $"Demande FNIG n° {demandes[0].Id} ({demandes[0].Personne}) renvoyée à l'identique : à envoyer, son erreur effacée ; le traitement de fond de RIG v2 l'envoie") +
            " au FNIG. Rien n'est envoyé d'ici.",
            [.. demandes.Select(d => d.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>Une colonne lue, en texte rogne (vide si NULL ou absente).</summary>
    private static string Texte(IReadOnlyDictionary<string, object?> colonnes, string colonne)
        => colonnes.TryGetValue(colonne, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "" : "";

    /// <summary>La demande, toutes ses colonnes (la copie de la desactivation les reprend, sauf l'identifiant).</summary>
    private static async Task<Demande?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT * FROM rcs.InterdictionGererNommee WITH (UPDLOCK) WHERE Id = @id", ct,
            new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        var colonnes = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++)
            if (!string.Equals(r.GetName(i), "Id", StringComparison.OrdinalIgnoreCase))
                colonnes[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        DateTime? Date(string colonne) => colonnes.TryGetValue(colonne, out var v) && v is DateTime d ? d : null;
        var personne = $"{Texte(colonnes, "Patronyme")} {Texte(colonnes, "Prenoms")}".Trim();
        return new Demande(id, personne.Length > 0 ? personne : $"demande n° {id}", Texte(colonnes, "Etat"),
            Texte(colonnes, "TypeDemande"),
            colonnes.TryGetValue("IdDemandeCasier", out var casier) && casier is not null,
            Date("DateJugement"), Date("DateDebut"), Date("DateFin"),
            Date("DateNaissance"), colonnes);
    }
}
