# Applique la FEUILLE NATIONALE de RIG v2 (wwwroot/kbis, KbisFromXMLHarmoniseXMLPreformat) aux extraits XML d'un dossier :
# c'est ainsi que RIG v2 tire d'un KBIS_XML les rubriques et les lignes de son extrait imprime. ExtraitKbisV2.cs l'appelle pour
# avoir, en face de l'extrait de la V3, les lignes exactes de celui de RIG v2 (plan-000b8029, lot 9, 17/12/2026).
#
#   python -m pip install --target <dossier> saxonche        (une fois : la feuille est en XSLT 2.0, .NET ne sait que 1.0)
#   python feuille-nationale.py <dossier saxonche> <dossier des .xml>     -> un .preform a cote de chaque .xml
#
# Le geste de RIG v2, tel quel (Outils/DLL/RigKBIS/KbisXml.cs, CreatePreform) : « infogreffe: » est retire du texte de la feuille,
# parce que le XML garde en base n'a pas ce prefixe.

import pathlib
import sys

sys.path.insert(0, sys.argv[1])
from saxonche import PySaxonProcessor  # noqa: E402  (le chemin vient de l'appelant)

ICI = pathlib.Path(__file__).resolve()
FEUILLE = next((ICI.parents[2] / "wwwroot" / "kbis").glob("KbisFromXMLHarmoniseXMLPreformat*.xsl"))

rates = 0
with PySaxonProcessor(license=False) as saxon:
    feuille = saxon.new_xslt30_processor().compile_stylesheet(
        stylesheet_text=FEUILLE.read_text(encoding="utf-8-sig").replace("infogreffe:", ""))
    for extrait in sorted(pathlib.Path(sys.argv[2]).glob("*.xml")):
        try:
            rendu = feuille.transform_to_string(xdm_node=saxon.parse_xml(xml_text=extrait.read_text(encoding="utf-8")))
            extrait.with_suffix(".preform").write_bytes(rendu.encode("utf-8"))
        except Exception as erreur:  # un extrait illisible n'arrete pas les autres : il est compte, et nomme
            rates += 1
            print(f"{extrait.name} : {erreur}", file=sys.stderr)
sys.exit(1 if rates else 0)
