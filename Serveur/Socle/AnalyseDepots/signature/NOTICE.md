# Modèle de détection de signatures manuscrites — provenance et licence

Fichier : `signature-detr-int8.onnx` (51 297 153 octets,
SHA-256 `ed7359d0eae5cdfa9d14ac5aa9af29b2ca86762dc6d4d0a6310459dc3af94583`).
Utilisé par `Serveur/Socle/AnalyseDepots/DetecteurSignature.cs` (lot 15 du plan-d1e0a60a),
sur le serveur, sans aucun envoi extérieur.

## Œuvre d'origine

- Modèle : **tech4humans/conditional-detr-50-signature-detector** (Hugging Face),
  https://huggingface.co/tech4humans/conditional-detr-50-signature-detector
  — fichier `model.safetensors` (174 075 684 octets,
  SHA-256 `d76af422bc714de4e13e585e25ed5cf64f2934c795f70450f642a3769c363bde`), téléchargé le 2026-12-18.
- Licence des poids : **Apache License 2.0** (fiche du modèle, section « License » :
  « Model Weights, Code and Training Materials – Apache 2.0 » ; étiquette `license:apache-2.0`).
  Texte complet : `LICENSE-Apache-2.0.txt`, à côté de ce fichier.
- Modèle de base : microsoft/conditional-detr-resnet-50 (Apache-2.0).
- Données d'entraînement déclarées : tech4humans/signature-detection (Apache-2.0), assemblé à partir de
  Tobacco800 et de signatures-xc8up (Roboflow 100, CC BY 4.0).
- Copyright : Tech4Humans (Samuel Lima Braz et contributeurs).

Écarté : tech4humans/yolov8s-signature-detector, poids sous **AGPL-3.0** (obligerait à publier le code qui l'utilise).

## Modifications (Apache-2.0, section 4 b)

Faites par Amitel le 2026-12-18 :

1. Export ONNX (opset 17) avec transformers 4.46.3 et torch 2.14 : entrée `pixel_values` [1, 3, 640, 640],
   sorties `scores` [1, 300] (sigmoïde des logits de la classe « signature », appliquée dans le graphe) et
   `boxes` [1, 300, 4] (centre x, centre y, largeur, hauteur, en fraction de l'image).
2. Quantification dynamique int8 (onnxruntime.quantization.quantize_dynamic : MatMul, Gemm, Conv ; poids QInt8),
   pour passer de 177 Mo à 51 Mo. Écart mesuré sur des pages réelles : moins de 0,03 sur la confiance.

Prétraitement attendu (celui du ConditionalDetrImageProcessor du modèle) : la page entière étirée à 640 × 640,
valeurs / 255, puis normalisées par canal (moyenne 0,485 / 0,456 / 0,406 ; écart type 0,229 / 0,224 / 0,225).
