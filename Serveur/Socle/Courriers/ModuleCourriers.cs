using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Identite;

namespace RigV3.Serveur.Socle.Courriers;

/// <summary>
/// Les routes des COURRIERS (TRA-013) et des ETIQUETTES (TRA-014) d'un greffe, lot 9 du plan-78e3a1ea : sur la base V3 du greffe de l'adresse
/// ouverte par le catalogue commun (aucun repli), l'agent admis (PolitiquesSocle.AgentAdmis) et porteur de la fonction de RIG v2 du geste
/// (RoutesCourriers.FonctionLibre ou FonctionType pour un courrier, FonctionEtiquettesInstances ou FonctionEtiquettesDeclarations pour une
/// planche). Un courrier s'ecrit dans la transaction d'un geste, trace au journal des gestes (EcrivainsEcrans.JouerAsync, comme ModuleEditions) ;
/// la liste des modeles et la planche d'etiquettes sont des lectures.
/// </summary>
internal sealed class ModuleCourriers : IModuleServeur
{
    public void Brancher(IEndpointRouteBuilder routes)
    {
        routes.MapGet(RoutesCourriers.Modeles, (string greffe, string? entite, string? id, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                BaseRig commune, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   var (dossier, refus) = await CourriersDuDossier.DossierAsync(cn, null, entite, id, ct);
                   if (dossier is null) return Refus(refus!);
                   // Les modeles de courriel du canal « courriel » (lot 24) : ceux du tableau des editions, sans ceux d'Amitel pour un autre agent.
                   var amitel = await droits.AppelantAsync(http, commune, cn, ct) is { EstAmitel: true };
                   return Results.Ok(new CourriersProposes(dossier.Entite, dossier.Id, dossier.Libelle,
                                                            await CourriersDuDossier.ModelesAsync(cn, null, dossier, ct),
                                                            await LecteurEditionsAttente.ModelesCourrielAsync(cn, amitel, ct))
                                     { EnvoiAmitel = await EditionsEvenementV2.ModeEnvoiActifAsync(cn, null, ct) });
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesCourriers.Ecrire, (string greffe, DemandeCourrier demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                BaseRig commune, DistributeurNumeros numeros, TimeProvider horloge, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi)
                       return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                   var (dossier, refus) = await CourriersDuDossier.DossierAsync(cn, null, demande.Entite, demande.IdSource, ct);
                   if (dossier is null) return Refus(refus!);
                   var modeles = await CourriersDuDossier.ModelesAsync(cn, null, dossier, ct);
                   var tous = new List<ModeleCourrierLu>();
                   foreach (var code in new[] { demande.Modele }.Concat(demande.Avec ?? []))
                   {
                       if (modeles.FirstOrDefault(m => string.Equals(m.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } trouve)
                           return Refuse(new ResultatGeste(false,
                               $"Le courrier « {code} » n'est pas proposé pour {dossier.Libelle} (modèle inconnu, inactif ou d'un autre type d'entité)."));
                       if (trouve.NonProduit is { } motif) return Refuse(new ResultatGeste(false, motif));
                       if (!tous.Contains(trouve)) tous.Add(trouve);
                   }
                   var modele = tous[0];
                   foreach (var fonction in tous.Select(m => m.Libre || m.Code == RoutesCourriers.CodeCourrierVide ? RoutesCourriers.FonctionLibre : RoutesCourriers.FonctionType).Distinct())
                       if (await droits.VerifierAsync(http, commune, moi, fonction, ct) is not { Autorise: true })
                           return Results.Json(new { motif = EditionsEtatsV2.NonAutorise(fonction) }, statusCode: StatusCodes.Status403Forbidden);
                   // Le courrier est date du jour du greffe (SED-015 CA05), pas de celui du serveur.
                   if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);
                   // Un courrier cree dans l'application se fabrique a la fin du geste : on verifie avant qu'il se fabrique, un refus n'ecrit rien.
                   foreach (var neuf in tous.Where(m => m.Neuf))
                       if (await CourriersNeufs.MotifNonFabriqueAsync(cn, neuf.Code, int.Parse(dossier.Id, CultureInfo.InvariantCulture), maintenant, ct) is { } non)
                           return Refuse(new ResultatGeste(false, non));
                   var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()) { Nom = "Ecrire" };
                   var resultat = await EcrivainsEcrans.JouerAsync(CourriersDuDossier.Ecran, nameof(CourriersDuDossier),
                       (g, jeton) => CourriersDuDossier.EcrireAsync(g, greffe, dossier, modele, [.. tous.Skip(1)], demande, jeton), cn, geste, moi, maintenant, numeros, ct);
                   if (!resultat.Fait) return Refuse(resultat);
                   // Les courriers crees dans l'application, dans l'ordre ou leurs editions sont ecrites : le courrier vide en tete, l'imprime de La Poste en dernier.
                   var ecrits = tous.Where(m => m.Code == RoutesCourriers.CodeCourrierVide).Concat(tous.Where(m => m.Code != RoutesCourriers.CodeCourrierVide)).ToList();
                   foreach (var (courrier, posee) in ecrits.Zip(resultat.Editions ?? []))
                       if (courrier.Neuf && posee.IdEdition > 0) await ProductionV3.ProduireAsync(cn, posee.IdEdition, maintenant, ct);
                   return Results.Ok(resultat);
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);

        routes.MapPost(RoutesCourriers.Etiquettes, (string greffe, DemandeEtiquettes demande, HttpContext http, CatalogueGreffes c, ServiceDroits droits,
                                                    BaseRig commune, TimeProvider horloge, CancellationToken ct)
               => ModuleEcransMain.SurLaBase(c, greffe, ct, async cn =>
               {
                   var instances = string.Equals(demande.Nature, RoutesCourriers.NatureInstances, StringComparison.OrdinalIgnoreCase);
                   if (!instances && !string.Equals(demande.Nature, RoutesCourriers.NatureDeclarations, StringComparison.OrdinalIgnoreCase))
                       return Results.BadRequest(new RefusGreffe(
                           $"Étiquettes « {demande.Nature} » inconnues : {RoutesCourriers.NatureInstances} ou {RoutesCourriers.NatureDeclarations}."));
                   if (await droits.AppelantAsync(http, commune, cn, ct) is not { } moi)
                       return Results.Json(new { motif = "Agent inconnu dans la base de ce greffe." }, statusCode: StatusCodes.Status403Forbidden);
                   var fonction = instances ? RoutesCourriers.FonctionEtiquettesInstances : RoutesCourriers.FonctionEtiquettesDeclarations;
                   if (await droits.VerifierAsync(http, commune, moi, fonction, ct) is not { Autorise: true })
                       return Results.Json(new { motif = EditionsEtatsV2.NonAutorise(fonction) }, statusCode: StatusCodes.Status403Forbidden);
                   if (await HorlogeGreffe.MaintenantAsync(c, greffe, horloge, ct) is not { } maintenant) return HorlogeGreffe.SansHeure(greffe);

                   List<EtiquettesDuGreffe.Etiquette> etiquettes;
                   string fichier;
                   if (instances)
                   {
                       var ids = (demande.Instances ?? []).Distinct().ToArray();
                       if (ids.Length == 0) return Results.UnprocessableEntity(new RefusGreffe("Choisissez au moins une instance."));
                       if (ids.Length > RoutesCourriers.InstancesAuPlus)
                           return Results.UnprocessableEntity(new RefusGreffe($"Au plus {RoutesCourriers.InstancesAuPlus} instances par planche."));
                       etiquettes = await EtiquettesDuGreffe.InstancesAsync(cn, ids, ct);
                       fichier = $"Etiquettes instances {maintenant:yyyyMMdd-HHmm}.pdf";
                   }
                   else
                   {
                       if (!DateTime.TryParseExact(demande.Jour?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour))
                           return Results.UnprocessableEntity(new RefusGreffe("Le jour des formalités est obligatoire (aaaa-mm-jj)."));
                       etiquettes = await EtiquettesDuGreffe.DeclarationsAsync(cn, jour, ct);
                       fichier = $"Etiquettes declarations {jour:yyyyMMdd}.pdf";
                   }
                   // « Aucun élément trouvé » : le message de RIG v2 pour un etat sans ligne (EditionsEtatsV2.AucunElement).
                   if (etiquettes.Count == 0) return Results.UnprocessableEntity(new RefusGreffe(EditionsEtatsV2.AucunElement));
                   var simples = await DonneesEdition.GreffeAsync(cn, null, greffe, maintenant, "", "", null, ct);
                   var (pdf, pages) = EtiquettesDuGreffe.Produire(simples, etiquettes);
                   return Results.Ok(new PlancheEtiquettes(fichier, pdf, etiquettes.Count, pages));
               }))
           .RequireAuthorization(PolitiquesSocle.AgentAdmis);
    }

    private static IResult Refus(CourriersDuDossier.RefusDossier refus)
        => Results.Json(new RefusGreffe(refus.Motif), statusCode: (int)refus.Statut);

    private static IResult Refuse(ResultatGeste resultat) => Results.Json(resultat, statusCode: StatusCodes.Status422UnprocessableEntity);
}
