-- REF-131 : DEUX COLONNES QUE LA DEMANDE DE CONTROLE D'UNE PIECE LIT DANS UNE LIASSE RECUE (lot 31 du plan-9ec7f16d, 25/12/2026).
-- apres: REF-002
--
-- REF-002 les avait laissees de cote : rien ne les lisait. Serveur/Socle/Echanges/DemandesControlePieces.cs en a besoin pour ecrire l'adresse et la forme juridique :
--   TYPE_VOIE.R_TYPEVOIE_VALEUR_NFEAI_RECEP              le code du type de voie dans une liasse (« RUE », que le greffe code « R ») ; comme ref.FormeJuridique.CodeNfeaiReception ;
--   FORME_JURIDIQUE_UTI.R_FORMEJURID_CAPITAL_VARIABLE    de deux formes au meme code, celle dont le capital, fixe ou variable, est celui de la liasse.
-- L'import (Serveur/Import/ReglesReferentiels.cs) les remplit. Une base deja importee les garde vides jusqu'a son prochain import (RigV3.Import --domaines ref) : sans type
-- de voie recu, aucune demande ne part et le journal technique le dit.
ALTER TABLE ref.TypeVoie ADD CodeNfeaiReception nvarchar(64) NULL;
ALTER TABLE ref.FormeJuridique ADD EstCapitalVariable bit NULL;
