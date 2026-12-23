using System.Text;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

// ============================================================ 7 bis. LES NON-INSCRITS ET LES COMMANDES D'UN AUTRE GREFFE (demande du 17/12/2026,
// conv-2688), sur la base et le serveur de BaseDocuments.cs, par l'ecran (le pont). Le champ du dossier propose aussi les non-inscrits
// (PropositionsCommandesWeb.cs) ; Valider les ecrit comme NéoRIG (EcritureCommandesWeb.ValiderAsync) ; une commande adressee a un autre greffe
// (codeGreffe de son flux) le dit. Identifiants du jeu : 3 186 000 et plus.
//
// L'ENTREE QUI REND CHAQUE PARTIE ROUGE si la regle etait fausse :
//   - le non-inscrit a l'identifiant 3180001, CELUI DU DOSSIER RCS D'ALPHA : sans cle a part, « Retenir » ou Valider prendrait ALPHA ;
//   - son SIREN est sur son entreprise seule, son non-inscrit n'en porte pas ; son adresse est la sienne, l'entreprise n'en a pas ;
//   - la commande VOISINE porte le nom d'ALPHA et le SIREN du non-inscrit : sans la recherche apres des noms voisins, ALPHA resterait propose,
//     et l'ecran ne dirait pas que le SIREN est celui d'un non-inscrit ;
//   - la commande 9317 est adressee a l'ANCIEN code de ce greffe, la 9999 a un greffe d'essai, la 4242 a un code inconnu : aucune n'est
//     « ailleurs » ; la 9318 est adressee a ce greffe ; la 8305 et la 7606, a un autre.
internal static class BancNonInscrits
{
    private const string Siren = "527600017", Numero = "2026NI00186", Cle = "N3180001";

    private static byte[] Flux(int id, string produit, string siren, string nom, string? codeGreffe)
        => Encoding.UTF8.GetBytes($"""
            <?xml version="1.0" encoding="utf-8"?>
            <documentParIdentifiantCommande>
              <identifiantCommande><referenceCommande>NI-{id}</referenceCommande></identifiantCommande>
              <coordonneesLivraison><adresseLigne1>ETUDE NON-INSCRITS</adresseLigne1><codePostal>38000</codePostal>
                <bureauDistributeur>GRENOBLE</bureauDistributeur><codePays>FR</codePays><adresseEmail>etude@exemple.fr</adresseEmail></coordonneesLivraison>
              <document><identifiantDocument><typeDeProduit>{produit}</typeDeProduit><identifiantPrivilegeNantissement>
                {(codeGreffe is null ? "" : $"<codeGreffe>{codeGreffe}</codeGreffe>")}<siren>{siren}</siren><nomDenoRequisition>{nom}</nomDenoRequisition>
                <typePrivilege>01</typePrivilege></identifiantPrivilegeNantissement></identifiantDocument><nbExemplaires>1</nbExemplaires></document>
            </documentParIdentifiantCommande>
            """);

    public static async Task JouerAsync(Action<bool, string> exiger, Func<string, (string Nom, object? Valeur)[], Task> sql, Func<string, Task<string>> valeur,
                                        ClientServeur client, string greffe)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "non-inscrits : " + quoi);
        static JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);

        await sql("""
            INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('RUE')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (3186001, '7', 'RUE', 'DU MARCHE', '38000', 'GRENOBLE', 'FRA');
            SET IDENTITY_INSERT rcs.Adresse OFF;
            INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('M')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature) VALUES (3186001, 'Physique'), (3186002, 'Physique');
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique) VALUES
                (3186001, 3186001, '527600017', 'M', '', 'GAMBIER', 'Clément', NULL), (3186002, 3186002, '', 'M', '', 'GAMBIER', 'Zoé', NULL);
            SET IDENTITY_INSERT rcs.Identite OFF;
            CREATE TABLE v2.NON_INSCRIT (NINSC_ID_NINSC int NOT NULL PRIMARY KEY, NINSC_ID_RPRTR int NULL, NINSC_NUM_SIREN varchar(9) NULL,
                NINSC_NUM_NON_INSCRIT varchar(11) NULL, NINSC_DATE_RADIATION datetime NULL, NINSC_ID_ADRBS int NULL);
            INSERT INTO v2.NON_INSCRIT VALUES (3180001, 3186001, NULL, '2026NI00186', NULL, 3186001), (3186002, 3186002, NULL, '2026NI00187', NULL, NULL);
            INSERT INTO v2.ETABLISSEMENT VALUES (1,NULL,3180001,'NQS',0,3186001);
            SET IDENTITY_INSERT rec.Inscription ON;
            INSERT INTO rec.Inscription (Id, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion)
                VALUES (3186901, '2022N00186', 'N', 0, '20220101', NULL, 0, 'C', '20220101');
            SET IDENTITY_INSERT rec.Inscription OFF;
            INSERT INTO v2.DEBITEUR_END VALUES (3186901, 3186001, 3186901, 3186001, 'GAMBIER CLEMENT', '527600017', NULL);
            INSERT INTO v2.CODE_MODELE_DOC VALUES ('ACNF_2_IMP', 'Certificat non faillite NI'), ('CNIRC_1_IMP', 'Certificat non inscrit RCS');
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('NOM_FICHIER_SCEAU_ET_SIGNATURE', 'Sceau', 'Sceau');
            
            INSERT INTO ref.Greffe (Code, Libelle, Ville, Etat) VALUES ('9318', 'GTC Banc', 'Banc', '1'), ('9317', 'GTC Ancien', 'Ancien', '1'), ('9999', 'GTC RECETTE', '.', '0'),
                ('8305', 'GTC Toulon', 'Toulon', '1'), ('7606', 'GTC Le Havre', 'Le Havre', '1');
            INSERT INTO ref.InformationGreffe (CodeGreffe, CodeGreffePourAdresse) VALUES ('9318', '9318');
            INSERT INTO ref.Commune (CodeInsee, Nom, LocalitePostale, CodePostal, CodeGreffe, EstPerime) VALUES ('38185','GRENOBLE','GRENOBLE','38000','9318',0);
            INSERT INTO ref.AncienCodeGreffe (Code, NouveauCode) VALUES ('9317', '9318');
            """, []);
        async Task Commande(int id, int famille, string produit, string siren, string nom, string? codeGreffe)
            => await sql("""
                INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE,
                    CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_FLUX, CMDWB_ETAT, CMDWB_DATE_MODIFICATION)
                VALUES (@id, 'IG', @r, @r, '20261001 08:34', @f, @p, @s, @n, CONVERT(varbinary(max), @flux), 'A', '20261001')
                """, [("@id", id), ("@r", $"NI-{id}"), ("@f", famille), ("@p", produit), ("@s", siren), ("@n", nom), ("@flux", Flux(id, produit, siren, nom, codeGreffe))]);
        await Commande(3186101, 11, "ET-CN", Siren, "GAMBIER CLEMENT", "9318");
        await Commande(3186102, 5, "FA-CF", Siren, "GAMBIER CLEMENT", null);
        await Commande(3186103, 2, "ET-CP", Siren, "ALPHA DOCUMENTS", "9318");
        await Commande(3186104, 2, "ET-CP", "418999999", "OMEGA MARINE", "8305");
        await Commande(3186105, 2, "ET-CP", "418000001", "ALPHA DOCUMENTS SARL", "7606");
        await Commande(3186106, 2, "ET-CP", "418999999", "OMEGA MARINE", "9317");
        await Commande(3186107, 2, "ET-CP", "418999999", "OMEGA MARINE", "9999");
        await Commande(3186108, 2, "ET-CP", "418999999", "OMEGA MARINE", "4242");

        var vue = await EcranCommandesWeb.OuvrirAsync(client, greffe);
        async Task<VueCommandesWeb> Agir(string geste, object? v) => await EcranCommandesWeb.AgirAsync(client, greffe, vue.Session, geste, V(v));
        static string Dites(RapprochementCw? r) => r is null ? "aucun rapprochement" : $"face {r.Face?.Dossier.Cle} ; {r.Pourquoi} ; "
            + string.Join(" | ", r.Propositions.Select(p => $"{p.Cle} {p.Gestion} {p.Designation} {p.Ressemblance} {p.Marque}"));
        try
        {
            // --- A. AUCUN DOSSIER RCS, UN NON-INSCRIT AU SIREN RECU : propose en premier, deja face a la commande, son adresse et ses inscriptions lues.
            var ni = (await Agir("Choisir", 3186101)).Panneau?.Rapprochement;
            Exiger(ni is { Face: { Dossier: { Cle: Cle, NonInscrit: true, Gestion: Numero, NbInscriptions: 1 }, LienSiren: "pareil", LienRaison: "pareil" } face }
                   && face.Dossier.Lignes is [{ Adresse: "7 RUE DU MARCHE, 38000 GRENOBLE" }]
                   && ni.Propositions[0] is { Cle: Cle, NonInscrit: true, Marque: "Le plus probable" }
                   && ni.Pourquoi == $"Aucun dossier RCS n'a le SIREN 527 600 017, mais un non-inscrit l'a : GAMBIER Clément ({Numero}).",
                $"le non-inscrit au SIREN recu est propose le premier, avec son adresse et ses inscriptions ({Dites(ni)})");
            var tapee = (await Agir("Proposer", "gambier")).Panneau?.Rapprochement;
            var parNumero = (await Agir("Proposer", "2026NI00187")).Panneau?.Rapprochement;
            var melee = (await Agir("Proposer", "documents")).Panneau?.Rapprochement;
            Exiger(tapee?.Propositions.Select(p => p.Cle).Order(StringComparer.Ordinal).SequenceEqual(["N3180001", "N3186002"]) == true
                   && parNumero?.Propositions is [{ Cle: "N3186002", NonInscrit: true }]
                   && melee is { Propositions: [{ NonInscrit: false }, { NonInscrit: false }] },
                $"l'agent tape un nom ou un numero : les non-inscrits repondent comme les dossiers ({Dites(tapee)} / {Dites(parNumero)} / {Dites(melee)})");

            // --- B. VALIDER UN ÉTAT D'ENDETTEMENT SUR LUI : la demande porte son numero et AUCUN dossier, l'état est commande sur SON entreprise, la
            // lettre n'a pas de source. Relue : « Rattachée au non-inscrit … ».
            await Agir("Proposer", "");
            var retenue = (await Agir("Retenir", Cle)).Panneau?.Rapprochement?.Retenue;
            var validee = await Agir("Decider", "Valider");
            Task<string> Demande(int id) => valeur($"""
                SELECT CONCAT(ISNULL(CAST(d.DMND_ID_DSRCS AS varchar(12)), '(null)'), '|', d.DMND_NUM_INDICATIF, '|', d.DMND_ETAT_DEMANDE) FROM v2.DEMANDE AS d
                JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = d.DMND_ID_DMND WHERE w.CMDWB_ID_CMDWB = {id} AND w.CMDWB_ETAT = 'V'
                """);
            Task<string> Editions(int id) => valeur($"""
                SELECT STRING_AGG(CONCAT(e.DMNED_CODE_MAQUETTE, ':', ISNULL(e.DMNED_CODE_ENTITE_SOURCE, '-'), ':', ISNULL(e.DMNED_LES_NUMEROS, '-')), ' / ')
                       WITHIN GROUP (ORDER BY e.DMNED_ID_DMNED) FROM v2.DEMANDE_EDITION AS e JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND
                WHERE w.CMDWB_ID_CMDWB = {id}
                """);
            var etat = await valeur("SELECT CONCAT(k.CMDEND_ID_ENTRP, '|', k.CMDEND_TYPE_INS_CMND) FROM v2.COMMANDE_ETAT_ENDETTEMENT AS k JOIN v2.COMMANDE_WEB AS w "
                                    + "ON w.CMDWB_ID_DMND = k.CMDEND_ID_DMND WHERE w.CMDWB_ID_CMDWB = 3186101");
            Exiger(retenue is { Code: Numero } && validee.Message is { Severite: "succes" } m && m.Texte.Contains($"rattachée au non-inscrit {Numero} (demande ", StringComparison.Ordinal)
                   && await Demande(3186101) == $"(null)|{Numero}|V" && etat == "3186001|N"
                   && await Editions(3186101) == $"EFORMA1_3_IMP:-:- / LOT2_ETAT_END_RSM:CMD_ETAT_END:{Siren}",
                $"Valider un etat d'endettement sur le non-inscrit, comme NéoRIG (« {validee.Message?.Texte} » ; demande {await Demande(3186101)} ; etat {etat} ; {await Editions(3186101)})");

            // --- C. LES CERTIFICATS ONT LES MAQUETTES D'UN NON-INSCRIT, le certificat de non RCS se delivre a lui (bloque sur un dossier RCS).
            await Agir("Choisir", 3186102);
            await Agir("Retenir", Cle);
            await Agir("Compteur", new { cible = "NonRcs", sens = "plus" });
            var certifiee = await Agir("Decider", "Valider");
            Exiger(certifiee.Message is { Severite: "succes" } && await Demande(3186102) == $"(null)|{Numero}|V"
                   && await Editions(3186102) == "EFORMA1_3_IMP:-:- / ACNF_2_IMP:-:- / CNIRC_1_IMP:-:-",
                $"Valider la non-faillite et la non-inscription d'un non-inscrit : ses maquettes, aucune source de dossier (« {certifiee.Message?.Texte} » ; {await Editions(3186102)})");
            await Agir("ChoisirOnglet", "Validee");
            var relue = (await Agir("Choisir", 3186101)).Panneau?.Traitee?.Rattachement;
            Exiger(relue?.StartsWith($"Rattachée au non-inscrit {Numero} · demande n° ", StringComparison.Ordinal) == true, $"relue en base, la commande dit son non-inscrit (« {relue} »)");
            await Agir("ChoisirOnglet", "ATraiter");

            // --- D. DES NOMS VOISINS AU MAUVAIS SIREN : le bon est un non-inscrit, il passe devant ALPHA.
            var voisine = (await Agir("Choisir", 3186103)).Panneau?.Rapprochement;
            Exiger(voisine is { Entites.Length: > 0, Face.Dossier.Cle: Cle } && voisine.Propositions.Any(p => p.Cle == "D3180001") && voisine.Propositions[0].Cle == Cle
                   && voisine.Pourquoi?.StartsWith("Aucun dossier RCS n'a le SIREN 527 600 017, mais un non-inscrit l'a", StringComparison.Ordinal) == true,
                $"le nom mene a ALPHA, le SIREN au non-inscrit : il passe devant ({Dites(voisine)})");

            // --- E. UNE COMMANDE ADRESSEE A UN AUTRE GREFFE LE DIT, dans la liste et en tete du detail ; celles d'ici, ou dont on ne sait rien, non.
            async Task<(string? Raison, string? Sorte, PanneauCw? P)> Lire(int id)
            {
                var v = await Agir("Choisir", id);
                var ligne = v.Lignes.FirstOrDefault(l => l.Id == id);
                return (ligne?.Raison, ligne?.SorteRaison, v.Panneau);
            }
            var toulon = await Lire(3186104);
            var havre = await Lire(3186105);
            Exiger(toulon is { Raison: "Autre greffe : Toulon (8305)", Sorte: "greffe", P.Raison: "Autre greffe : Toulon (8305)" }
                   && toulon.P.Rapprochement?.Pourquoi == "Cette commande est adressée au greffe de Toulon : elle ne relève pas de ce greffe.",
                $"adressee a Toulon : la liste et le detail le disent (« {toulon.Raison} », « {toulon.P?.Rapprochement?.Pourquoi} »)");
            Exiger(havre.P?.Rapprochement?.Pourquoi == "Cette commande est adressée au greffe du Havre : elle ne relève pas de ce greffe. Un dossier d'ici porte pourtant son SIREN : à vous de juger.",
                $"adressee au Havre, un dossier d'ici a son SIREN : les deux sont dits (« {havre.P?.Rapprochement?.Pourquoi} »)");
            foreach (var (id, quoi) in new[] { (3186103, "a ce greffe"), (3186106, "a l'ancien code de ce greffe"), (3186107, "a un greffe d'essai"), (3186108, "a un code inconnu") })
            {
                var lue = await Lire(id);
                Exiger(lue is { Sorte: "attente" } && lue.P?.Rapprochement?.Pourquoi?.Contains("ne relève pas", StringComparison.Ordinal) != true,
                    $"adressee {quoi} : pas « autre greffe » (« {lue.Raison} », « {lue.P?.Rapprochement?.Pourquoi} »)");
            }

            // --- F. LES STATISTIQUES COMPTENT COMME LA LISTE : l'automate a rate les six commandes a traiter ; les deux d'ailleurs, sous « Autre greffe ».
            await sql("""
                INSERT INTO soc.Journal (Source, IdAgent, Agent, Ecran, Famille, Objet, IdObjet, Verbe, Apres)
                SELECT 'v3', (SELECT MIN(Id) FROM soc.Compte), 'Automate des commandes web', @ecran, 'demande', 'la commande web', CAST(CMDWB_ID_CMDWB AS varchar(12)), 'a ouvert',
                       N'{"reussi":false,"raison":"Retenez le débiteur dans le rapprochement pour rattacher la commande.","candidats":0}'
                FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB BETWEEN 3186103 AND 3186108
                """, [("@ecran", AutomateCommandesWeb.Ecran)]);
            var neuve = await EcranCommandesWeb.OuvrirAsync(client, greffe);
            EcranCommandesWeb.Fermer(neuve.Session);
            var raisons = string.Join(" | ", (neuve.Statistiques?.Raisons ?? []).Select(r => $"{r.Nombre} {r.Texte}"));
            Exiger(neuve.Statistiques?.Ratees == 6 && raisons == "4 Aucun débiteur trouvé | 2 Autre greffe", $"les statistiques comptent a part les commandes d'un autre greffe ({raisons})");
            // --- G. AU PANIER DE « RÉQUISITIONS », PUIS LE PROGRAMME FERME ET ROUVERT : le non-inscrit est relu parmi les non-inscrits (jamais « introuvable »),
            // avec les certificats de non-opposition a une fusion ou a une TUP (lot 1 du plan-9ec7f16d, reunion avec le plan-faba250a).
            await sql(RigV3.Bancs.FichesRechercheRequi.Creer, []);
            var requi = EcranRequisitions.Ouvrir(client, greffe);
            async Task<VueRequisitions> Requi(string geste, object? v) => requi = await EcranRequisitions.AgirAsync(client, greffe, requi.Session, geste, V(v));
            await Requi("Critere", new { champ = "CritRaisonSociale", valeur = "GAMBIER" });
            await Requi("Rechercher", null);
            await Requi("AjouterAuPanier", requi.Trouvees.First(t => t.Designation == "GAMBIER Clément").Rang);
            await Requi("Article", new { champ = "NbCertifNonRcs", valeur = "1" });
            await Requi("Article", new { champ = "NbNonOppoFusion", valeur = "2" });
            var avant = requi;
            EcranRequisitions.Fermer(requi.Session);
            requi = await EcranRequisitions.RouvrirAsync(client, greffe, JsonSerializer.SerializeToElement(avant.Saisie, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            Exiger(avant.NbPanier == 1 && requi.NbPanier == 1 && requi.Panier.SequenceEqual(avant.Panier) && requi.Articles is { NbCertifNonRcs: 1, NbNonOppoFusion: 2 } && requi.Message == "",
                $"un non-inscrit au panier des requisitions revient, relu en base, avec ses articles ({requi.NbPanier} commande(s), « {requi.Message} »)");
            EcranRequisitions.Fermer(requi.Session);
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }
    }
}
