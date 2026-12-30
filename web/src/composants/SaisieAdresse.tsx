// LA SAISIE D'UNE ADRESSE ET D'UNE IDENTITE, COMMUNE A TOUS LES DOMAINES (lot 4 du plan « Reconstruction de RIG — phase 3 »,
// plan-78e3a1ea, 18/12/2026 : TRA-023). UN composant, celui de RIG v2 (RCS\DLL\RigAdresse\frmSaisieAdresseRig.cs pour l'adresse,
// PROC_BE\OPE_IDENTITE.cs pour l'identite), avec les listes de reference du greffe (Serveur/Socle/References, par Pont/ReferencesCommunes.cs) :
//   - ChampCommune : la LISTE POSTALE. Des deux premiers chiffres du code postal, en France, la commune se choisit parmi celles du code
//     postal, affichees « NOM (CODE POSTAL) » (RigChargerCodePostal) ; la prendre pose la commune en majuscules ET le code postal (:655-662).
//     Une seule commune pour un code postal complet est prise d'office (la liste de RIG v2 n'a alors qu'une ligne, :160). A l'etranger,
//     pas de liste : la commune est libre. Les formulaires generes l'utilisent pour tout champ « Commune », « Ville » ou « Localité » que
//     suit un « Code postal » de la meme section (web/src/ecrans/formes/commun.tsx, Sections).
//   - SaisieAdresse : l'adresse entiere (pays, numero et complement, type de voie, voie, complement d'adresse, boite postale, code postal,
//     commune, cedex) et, avec `identite`, l'identite (civilite, nom, prenoms, naissance, nationalite), leurs listes d'etat civil, et les
//     lignes de l'adresse telles que RIG v2 les imprime (lignesAdresse : frmSaisieAdresseRig.Adresse, :166-225).
// Le controle complet (commune bien dans la liste postale, departement compatible avec la commune de naissance...) est celui du serveur :
// controlerAdresse, que l'ecrivain d'un domaine rejoue aussi dans sa transaction (ReferencesCommunes.ControlerAsync).
// Sans serveur (demonstration), les listes sont vides, leur motif s'affiche sous le champ, la saisie reste libre.
// Mode d'emploi : docs/reconstruction/transverse-references.md ; preuve : SaisieAdresse.test.tsx.

import { Bloc, Mosaique } from './Mosaique'
import { useEffect, useId, useState, type ReactNode } from 'react'
import { appeler } from '../pont'
import { ChampSuggere } from './ChampSuggere'
import { normaliser } from '../format'

/** Le pays d'une adresse francaise (RoutesReferences.France). */
export const FRANCE = 'FRA'

export interface CommuneReference { nom: string; codePostal: string; insee: string; departement: string; affichage: string }
export interface CommunesTrouvees { communes: CommuneReference[]; message: string | null }
export interface ValeurReference { code: string; libelle: string; saisissable: boolean; affichage: string }
export interface ListeReference { liste: string; libelle: string; valeurs: ValeurReference[]; message: string | null }

/** Une adresse saisie (Contrats/Socle/References.cs, AdresseSaisie). */
export interface AdresseSaisie {
  pays?: string; numero?: string; complementNumero?: string; typeVoie?: string; voie?: string; complement?: string
  boitePostale?: string; codePostal?: string; commune?: string; cedex?: string
}

/** Une identite saisie (IdentiteSaisie) ; dateNaissance en aaaa-mm-jj. */
export interface IdentiteSaisie {
  civilite?: string; nom?: string; prenoms?: string; dateNaissance?: string; paysNaissance?: string; departementNaissance?: string
  communeNaissance?: string; nationalite?: string
}

export interface AdresseControlee {
  valide: boolean; erreurs: { champ: string; message: string }[]; adresse: AdresseSaisie | null; lignes: string[]; codeInsee: string | null
}

/** La liste postale de `codePostal` (Pont/ReferencesCommunes.cs, References.Communes). */
export const chercherCommunes = (codePostal: string, pays?: string, ressortSeulement = false) =>
  appeler<CommunesTrouvees>('References.Communes', codePostal, pays ?? FRANCE, ressortSeulement)

/** Une liste d'etat civil, ses seules valeurs utilisables en saisie (References.Liste). */
export const lireListe = (liste: string) => appeler<ListeReference>('References.Liste', liste, null)

/** Le controle du serveur (References.Controler) : les erreurs par champ, l'adresse mise en forme et ses lignes. */
export const controlerAdresse = (adresse: AdresseSaisie | null, identite: IdentiteSaisie | null = null, ressortSeulement = false) =>
  appeler<AdresseControlee>('References.Controler', adresse, identite, ressortSeulement)

/** Le pays est-il la France ? Vide aussi : RIG v2 met « FRA » a un pays vide (frmSaisieAdresseRig.cs:665-669). */
export const enFrance = (pays: string | undefined) => {
  const p = normaliser((pays ?? '').trim())
  return p === '' || p === 'fra' || p === 'france'
}

/** « REIMS (51100) » -> la commune et son code postal ; null pour un autre texte. */
export function communeChoisie(texte: string, communes: readonly CommuneReference[]): CommuneReference | null {
  return communes.find((c) => c.affichage === texte.trim()) ?? null
}

/** Le delai avant de demander la liste postale : le temps de finir de taper le code postal. */
export const DELAI_LISTE_POSTALE = 250

/**
 * La liste postale du code postal saisi : rien avant deux caracteres ni hors de France (frmSaisieAdresseRig.cs:131, :143) ; la reponse
 * d'un code postal remplace celle du precedent (jamais une liste en retard).
 */
export function useListePostale(codePostal: string, pays?: string, ressortSeulement = false): CommunesTrouvees {
  const [trouvees, poser] = useState<CommunesTrouvees>({ communes: [], message: null })
  const cp = codePostal.trim()
  const france = enFrance(pays)
  useEffect(() => {
    if (!france || cp.length < 2) { poser({ communes: [], message: null }); return }
    let actuel = true
    const minuteur = setTimeout(() => {
      chercherCommunes(cp, FRANCE, ressortSeulement).then(
        (r) => { if (actuel) poser(r) },
        (e: unknown) => { if (actuel) poser({ communes: [], message: e instanceof Error ? e.message : String(e) }) })
    }, DELAI_LISTE_POSTALE)
    return () => { actuel = false; clearTimeout(minuteur) }
  }, [cp, france, ressortSeulement])
  return trouvees
}

/**
 * LE CHAMP COMMUNE A LISTE POSTALE. `choisir` recoit la commune prise dans la liste et son code postal ; une frappe libre remonte par
 * `changer`. Habille comme un champ des formulaires generes (rig-saisie-champ), son motif (aucune commune, pas de serveur) dessous.
 */
export function ChampCommune({ libelle, codePostal, pays, valeur, changer, choisir, erreur, requis = false, lecture = false, ressortSeulement = false }: {
  libelle: string; codePostal: string; pays?: string | undefined; valeur: string; changer: (v: string) => void
  choisir: (commune: string, codePostal: string) => void; erreur?: ReactNode; requis?: boolean; lecture?: boolean
  ressortSeulement?: boolean
}) {
  const idAide = useId()
  const { communes, message } = useListePostale(codePostal, pays, ressortSeulement)
  // Une seule commune pour un code postal complet, et rien de saisi : RIG v2 la montre seule dans sa liste, elle est prise.
  const seule = communes.length === 1 && codePostal.trim().length === 5 && valeur.trim() === '' ? communes[0] : null
  useEffect(() => { if (seule && !lecture) choisir(seule.nom, seule.codePostal) }, [seule, lecture, choisir])
  const aide = erreur ?? (enFrance(pays) && codePostal.trim().length >= 2 ? message : null)
  return (
    <label className={`rig-saisie-champ rig-saisie-commune${erreur ? ' rig-saisie-champ--erreur' : ''}${requis && !lecture && valeur.trim() === '' ? ' rig-saisie-champ--attendu' : ''}`}>
      <span className="rig-saisie-champ__libelle">
        {libelle}{requis && !lecture && <> <span className="rig-saisie-champ__requis">requis</span></>}
      </span>
      {/* Le nombre de communes de la liste dans l'invite du champ vide : a cote du libelle, il le coupait sur deux lignes et decalait le
          champ dans la tuile (capture du bureau cache, 18/12/2026). */}
      <ChampSuggere className="rig-saisie-champ__saisie" aria-label={libelle} valeur={valeur} disabled={lecture}
                    placeholder={communes.length > 0 && !lecture
                      ? `${communes.length} commune${communes.length > 1 ? 's' : ''} pour ${codePostal.trim()} : choisir…` : undefined}
                    suggestions={communes.map((c) => c.affichage)}
                    aria-invalid={erreur ? true : undefined} aria-describedby={aide ? idAide : undefined}
                    changer={(v) => {
                      const c = communeChoisie(v, communes)
                      if (c) choisir(c.nom, c.codePostal)
                      else changer(v)
                    }} />
      {aide && <span className={erreur ? 'rig-saisie-champ__erreur' : 'rig-saisie-commune__aide'} id={idAide}>{aide}</span>}
    </label>
  )
}

/** Les lignes d'une adresse comme RIG v2 les imprime (frmSaisieAdresseRig.Adresse, :166-225), sans la ligne de type special. */
export function lignesAdresse(a: AdresseSaisie, libellePays?: string): string[] {
  const ligne = (...parties: (string | undefined)[]) => parties.map((p) => (p ?? '').trim()).filter((p) => p !== '').join(' ')
  const lignes: string[] = []
  const voie = ligne(a.numero, a.complementNumero, a.typeVoie, a.voie)
  if (voie) lignes.push(voie)
  if ((a.boitePostale ?? '').trim()) lignes.push(ligne('BP', a.boitePostale, a.complement))
  else if ((a.complement ?? '').trim()) lignes.push(ligne(a.complement))
  const ville = ligne(a.codePostal, (a.commune ?? '').toUpperCase(), (a.cedex ?? '').trim() ? `CEDEX ${a.cedex}` : undefined)
  if (ville) lignes.push(ville)
  if (!enFrance(a.pays)) lignes.push(libellePays ?? a.pays ?? '')
  return lignes
}

/** Les listes d'etat civil, lues une fois par composant ; une liste absente (pas de serveur) est vide, son motif garde. */
function useListes(noms: readonly string[]): Record<string, ListeReference | undefined> {
  const [listes, poser] = useState<Record<string, ListeReference | undefined>>({})
  const cle = noms.join(',')
  useEffect(() => {
    let actuel = true
    for (const nom of cle.split(',')) {
      lireListe(nom).then(
        (l) => { if (actuel) poser((avant) => ({ ...avant, [nom]: l })) },
        (e: unknown) => { if (actuel) poser((avant) => ({ ...avant, [nom]: { liste: nom, libelle: '', valeurs: [], message: e instanceof Error ? e.message : String(e) } })) })
    }
    return () => { actuel = false }
  }, [cle])
  return listes
}

/** Un champ a liste d'etat civil : ses libelles en suggestions (le serveur reconnait le code ou le libelle). */
function ChampListe({ libelle, liste, valeur, changer, erreur, lecture }: {
  libelle: string; liste: ListeReference | undefined; valeur: string; changer: (v: string) => void; erreur?: string | undefined; lecture: boolean
}) {
  const idErreur = useId()
  return (
    <label className={`rig-saisie-champ${erreur ? ' rig-saisie-champ--erreur' : ''}`}>
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      <ChampSuggere className="rig-saisie-champ__saisie" aria-label={libelle} valeur={valeur} changer={changer} disabled={lecture}
                    suggestions={(liste?.valeurs ?? []).map((v) => v.libelle)}
                    aria-invalid={erreur ? true : undefined} aria-describedby={erreur ? idErreur : undefined} />
      {erreur && <span className="rig-saisie-champ__erreur" id={idErreur}>{erreur}</span>}
    </label>
  )
}

function ChampTexte({ libelle, valeur, changer, erreur, lecture, type = 'text', requis = false }: {
  libelle: string; valeur: string; changer: (v: string) => void; erreur?: string | undefined; lecture: boolean; type?: string; requis?: boolean
}) {
  const idErreur = useId()
  return (
    <label className={`rig-saisie-champ${erreur ? ' rig-saisie-champ--erreur' : ''}`}>
      <span className="rig-saisie-champ__libelle">
        {libelle}{requis && !lecture && <> <span className="rig-saisie-champ__requis">requis</span></>}
      </span>
      <input className="rig-saisie-champ__saisie" aria-label={libelle} type={type} value={valeur} disabled={lecture}
             aria-invalid={erreur ? true : undefined} aria-describedby={erreur ? idErreur : undefined}
             onChange={(e) => changer(e.target.value)} />
      {erreur && <span className="rig-saisie-champ__erreur" id={idErreur}>{erreur}</span>}
    </label>
  )
}

/**
 * LE COMPOSANT UNIQUE : une adresse et, avec `identite`, une identite. `erreurs` : les messages du controle du serveur par champ du
 * contrat (« Commune », « DepartementNaissance »...), ceux de controlerAdresse. L'ecran qui l'utilise tient les valeurs.
 */
export function SaisieAdresse({ adresse, changer, identite, changerIdentite, erreurs = {}, lecture = false, ressortSeulement = false }: {
  adresse: AdresseSaisie; changer: (a: AdresseSaisie) => void
  identite?: IdentiteSaisie | undefined; changerIdentite?: ((i: IdentiteSaisie) => void) | undefined
  erreurs?: Record<string, string>; lecture?: boolean; ressortSeulement?: boolean
}) {
  const listes = useListes(identite ? ['pays', 'typesVoie', 'civilites', 'nationalites', 'departements'] : ['pays', 'typesVoie'])
  const poser = (champ: keyof AdresseSaisie) => (v: string) => changer({ ...adresse, [champ]: v })
  const poserId = (champ: keyof IdentiteSaisie) => (v: string) => changerIdentite?.({ ...(identite ?? {}), [champ]: v })
  const lignes = lignesAdresse(adresse, adresse.pays)
  const neEnFrance = enFrance(identite?.paysNaissance)
  return (
    <Mosaique>
      {identite && (
        <Bloc titre="Identité" teinte="violet" large><div className="rig-bloc__champs">
          <ChampListe libelle="Civilité" liste={listes.civilites} valeur={identite.civilite ?? ''} changer={poserId('civilite')} erreur={erreurs.Civilite} lecture={lecture} />
          <ChampTexte libelle="Nom" valeur={identite.nom ?? ''} changer={poserId('nom')} erreur={erreurs.Nom} lecture={lecture} requis />
          <ChampTexte libelle="Prénoms" valeur={identite.prenoms ?? ''} changer={poserId('prenoms')} erreur={erreurs.Prenoms} lecture={lecture} />
          <ChampTexte libelle="Date de naissance" type="date" valeur={identite.dateNaissance ?? ''} changer={poserId('dateNaissance')} erreur={erreurs.DateNaissance} lecture={lecture} />
          <ChampListe libelle="Pays de naissance" liste={listes.pays} valeur={identite.paysNaissance ?? ''} changer={poserId('paysNaissance')} erreur={erreurs.PaysNaissance} lecture={lecture} />
          {/* OPE_IDENTITE : en France, le departement et la commune de la liste ; ailleurs, le lieu de naissance libre (:96-116). */}
          {neEnFrance && <ChampListe libelle="Département de naissance" liste={listes.departements} valeur={identite.departementNaissance ?? ''} changer={poserId('departementNaissance')} erreur={erreurs.DepartementNaissance} lecture={lecture} />}
          <ChampTexte libelle={neEnFrance ? 'Commune de naissance' : 'Lieu de naissance'} valeur={identite.communeNaissance ?? ''} changer={poserId('communeNaissance')} erreur={erreurs.CommuneNaissance} lecture={lecture} />
          <ChampListe libelle="Nationalité" liste={listes.nationalites} valeur={identite.nationalite ?? ''} changer={poserId('nationalite')} erreur={erreurs.Nationalite} lecture={lecture} />
        </div></Bloc>
      )}
      <Bloc titre="Adresse" teinte="vert" large><div className="rig-bloc__champs">
        <ChampListe libelle="Pays" liste={listes.pays} valeur={adresse.pays ?? ''} changer={poser('pays')} erreur={erreurs.Pays} lecture={lecture} />
        <ChampTexte libelle="N° de voie" valeur={adresse.numero ?? ''} changer={poser('numero')} lecture={lecture} />
        <ChampTexte libelle="Complément du numéro" valeur={adresse.complementNumero ?? ''} changer={poser('complementNumero')} lecture={lecture} />
        <ChampListe libelle="Type de voie" liste={listes.typesVoie} valeur={adresse.typeVoie ?? ''} changer={poser('typeVoie')} erreur={erreurs.TypeVoie} lecture={lecture} />
        <ChampTexte libelle="Voie" valeur={adresse.voie ?? ''} changer={poser('voie')} erreur={erreurs.Voie} lecture={lecture} />
        <ChampTexte libelle="Complément d'adresse" valeur={adresse.complement ?? ''} changer={poser('complement')} lecture={lecture} />
        <ChampTexte libelle="Boîte postale" valeur={adresse.boitePostale ?? ''} changer={poser('boitePostale')} lecture={lecture} />
        <ChampTexte libelle="Code postal" valeur={adresse.codePostal ?? ''} changer={poser('codePostal')} erreur={erreurs.CodePostal} lecture={lecture} requis={enFrance(adresse.pays)} />
        <ChampCommune libelle="Commune" codePostal={adresse.codePostal ?? ''} pays={adresse.pays} valeur={adresse.commune ?? ''} lecture={lecture}
                      ressortSeulement={ressortSeulement} erreur={erreurs.Commune} requis changer={poser('commune')}
                      choisir={(commune, codePostal) => changer({ ...adresse, commune, codePostal })} />
        <ChampTexte libelle="Cedex" valeur={adresse.cedex ?? ''} changer={poser('cedex')} lecture={lecture} />
        {lignes.length > 0 && (
          <div className="rig-saisie-adresse__apercu" role="note" aria-label="Adresse telle qu'elle s'imprimera">
            {lignes.map((l, i) => <div key={i}>{l}</div>)}
          </div>
        )}
      </div></Bloc>
    </Mosaique>
  )
}

/** Le champ « Code postal » de la meme section qui accompagne un champ commune (« Commune », « Ville », « Localité », « Domicile —
 *  commune » avec « Domicile — code postal ») ; null si le champ n'est pas une commune ou si la section n'a pas son code postal. */
export function codePostalDuChamp(libelles: readonly string[], libelle: string): string | null {
  const plat = normaliser(libelle.trim())
  const m = /^(.*?)(commune|ville|localite)$/.exec(plat)
  if (!m) return null
  const attendu = `${m[1]}code postal`
  return libelles.find((l) => normaliser(l.trim()) === attendu) ?? null
}
