// LES MATIERES DU CIEL du carnet Jarvitel : astre, planetes, anneaux, etoiles, trainee, fond (conv-2629).
// Les couleurs sont celles de la palette retenue (« Or et encre », l'or et l'encre de la charte de RIG) : la conversion
// de couleurs de three.js est coupee.

import {
  AdditiveBlending, BufferAttribute, BufferGeometry, CanvasTexture, Color, ColorManagement, DoubleSide, Group, Mesh,
  MeshBasicMaterial, OrthographicCamera, PlaneGeometry, Points, RingGeometry, Scene, ShaderMaterial, SphereGeometry,
  Sprite, SpriteMaterial, Vector3, Vector4, WebGLRenderTarget, type Texture, type WebGLRenderer,
} from 'three'
import { DISTANCE } from './placement'

ColorManagement.enabled = false

const BRUIT = `
float h3(vec3 p){p=fract(p*.3183099+.1);p*=17.;return fract(p.x*p.y*p.z*(p.x+p.y+p.z));}
float n3(vec3 x){vec3 i=floor(x),f=fract(x);f=f*f*(3.-2.*f);return mix(mix(mix(h3(i),h3(i+vec3(1,0,0)),f.x),mix(h3(i+vec3(0,1,0)),h3(i+vec3(1,1,0)),f.x),f.y),mix(mix(h3(i+vec3(0,0,1)),h3(i+vec3(1,0,1)),f.x),mix(h3(i+vec3(0,1,1)),h3(i+vec3(1,1,1)),f.x),f.y),f.z);}
float fbm(vec3 p){float a=.5,s=0.;for(int i=0;i<5;i++){s+=a*n3(p);p=p*2.03+7.1;a*=.5;}return s;}`
const GLOBE = `varying vec3 vN,vP,vO,vV;void main(){vO=position;vec4 w=modelMatrix*vec4(position,1.);vP=w.xyz;vN=normalize(mat3(modelMatrix)*normal);vV=normalize(cameraPosition-w.xyz);gl_Position=projectionMatrix*viewMatrix*w;}`
const A_PLAT = `varying vec2 p;void main(){p=position.xy;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}`
const ajoutee = { transparent: true, depthWrite: false, blending: AdditiveBlending } as const

export const sphere = new SphereGeometry(1, 64, 48)
const plan = new PlaneGeometry(1, 1)

/** Une planete porte la capture de son ecran (`carte`), une lune ou un ecran sans capture une roche teintee. */
export function matiereGlobe(teinte: string, lune = false) {
  return new ShaderMaterial({
    uniforms: {
      carte: { value: null as Texture | null }, cadre: { value: new Vector4(0, 0, 1, 1) }, image: { value: 0 }, lune: { value: lune ? 1 : 0 },
      teinte: { value: new Color(teinte) }, bord: { value: new Color('#fff') }, soleil: { value: new Vector3() }, gris: { value: 0 }, pan: { value: 0 },
    },
    vertexShader: GLOBE,
    fragmentShader: `uniform sampler2D carte;uniform vec4 cadre;uniform vec3 teinte,bord,soleil;uniform float image,lune,gris,pan;varying vec3 vN,vP,vO,vV;${BRUIT}
void main(){vec3 N=normalize(vN),V=normalize(vV),R=normalize(cross(vec3(0,1,0),V)),U=cross(V,R);
vec2 s=asin(clamp(vec2(dot(N,R),dot(N,U)),-1.,1.))/3.14159+.5;s.x=abs(mod(s.x+pan+1.,2.)-1.);
vec3 c=texture2D(carte,vec2(cadre.x+cadre.z*s.x,1.-(cadre.y+cadre.w*(1.-s.y)))).rgb;float l=dot(c,vec3(.3,.59,.11));
c=mix(c*teinte,c*teinte*teinte*1.12,.45);vec3 roche=mix(teinte*(.34+.8*fbm(vO*2.3+3.)),bord*(.55+.5*fbm(vO*3.)),lune);
c=mix(roche,c,image);l=mix(dot(roche,vec3(.33)),l,image);c=mix(c,vec3(l)*.62,gris);
vec3 S=normalize(normalize(soleil-vP)*.58+V*.76);float k=dot(N,S),jour=smoothstep(-.12,.75,k),nuit=(1.-l)*smoothstep(.1,.5,1.-l)*image*(1.-gris);
vec3 o=c*mix(vec3(.20,.19,.18),vec3(1.1),jour)+nuit*vec3(1.,.72,.38)*(1.-smoothstep(-.2,.3,k))*.5;o=mix(o,bord*(.62+.5*jour),lune*.72);
o+=bord*pow(1.-max(dot(N,V),0.),3.)*(.25+1.1*jour);o+=pow(max(dot(reflect(-S,N),V),0.),60.)*.2*(1.-gris);
gl_FragColor=vec4(o,1.);}`,
  })
}

const halos = new Map<number, CanvasTexture>()
function textureHalo(durete: number) {
  let texture = halos.get(durete)
  if (!texture) {
    const toile = document.createElement('canvas')
    toile.width = toile.height = 256
    const g = toile.getContext('2d')!, image = g.createImageData(256, 256)
    for (let y = 0; y < 256; y++) for (let x = 0; x < 256; x++) {
      const i = (y * 256 + x) * 4, r = Math.hypot(x - 127.5, y - 127.5) / 127.5
      image.data.fill(255, i, i + 3)
      // Un grain d'une nuance : sans lui, le degrade fait des marches visibles.
      image.data[i + 3] = 255 * Math.max(0, 1 - r) ** durete + (Math.random() - .5) * 2
    }
    g.putImageData(image, 0, 0)
    halos.set(durete, texture = new CanvasTexture(toile))
  }
  return texture
}
export function halo(couleur: string, opacite: number, durete = 2.4) {
  return new Sprite(new SpriteMaterial({ map: textureHalo(durete), color: new Color(couleur), opacity: opacite, ...ajoutee }))
}

export interface Vivant { avancer(t: number): void }

/** L'astre Jarvitel. */
export function creerSoleil(rayon: number): Group & Vivant {
  const matiere = new ShaderMaterial({
    uniforms: { t: { value: 0 }, a: { value: new Color('#6e3c08') }, b: { value: new Color('#c8892f') }, c: { value: new Color('#fff0c2') }, bord: { value: new Color('#ffd27a') } },
    vertexShader: GLOBE,
    fragmentShader: `uniform float t;uniform vec3 a,b,c,bord;varying vec3 vN,vP,vO,vV;${BRUIT}
void main(){float f=1.-max(dot(normalize(vN),normalize(vV)),0.);vec3 q=vO*2.1;float n=fbm(q+vec3(t*.06,0.,t*.09)),m=fbm(q*2.1+n*2.2-t*.07);
vec3 o=mix(a,b,smoothstep(.3,.66,n));o=mix(o,c,smoothstep(.52,.8,m)*(.35+.65*f));o+=bord*pow(f,2.2)*.95;gl_FragColor=vec4(o,1.);}`,
  })
  const corps = new Mesh(sphere, matiere), pres = halo('#e8a545', .95, 1.7), loin = halo('#a1661f', .5, 2.2)
  corps.scale.setScalar(rayon)
  pres.position.z = -rayon * .2
  loin.position.z = -rayon * .6
  loin.scale.setScalar(rayon * 9.2)
  return Object.assign(new Group().add(loin, pres, corps), {
    avancer(t: number) {
      matiere.uniforms.t!.value = t
      pres.scale.setScalar(rayon * 4.2 * (1 + .04 * Math.sin(t * 1.1)))
      loin.material.opacity = .46 + .08 * Math.sin(t * .8)
    },
  })
}

/** Un anneau : son trait, sa poussiere, et un eclat qui en fait le tour. */
export function creerAnneau(rayon: number, couleur: string, largeur: number, force: number, trait: number) {
  const matiere = new ShaderMaterial({
    uniforms: { t: { value: 0 }, R: { value: rayon }, w: { value: largeur }, f: { value: force }, lw: { value: trait }, c: { value: new Color(couleur) } },
    transparent: true, depthWrite: false, side: DoubleSide, vertexShader: A_PLAT,
    fragmentShader: `uniform float t,R,w,f,lw;uniform vec3 c;varying vec2 p;${BRUIT}
void main(){float r=length(p),a=atan(p.y,p.x),d=r-R,aa=fwidth(r),l=1.-smoothstep(lw,lw+aa*1.4,abs(d));
float po=exp(-d*d/(w*w*.22))*(.25+.9*fbm(vec3(cos(a)*3.,sin(a)*3.,r*2.6)))*.3,u=fract(-a/6.28318+t*.045),e=pow(u,9.)*smoothstep(1.,.965,u);
gl_FragColor=vec4(c,(l*(.68+.5*e)+po*(1.+1.2*e))*f);}`,
  })
  return Object.assign(new Mesh(new RingGeometry(Math.max(.1, rayon - largeur), rayon + largeur, 220, 1), matiere), {
    avancer(t: number) { matiere.uniforms.t!.value = t },
    force(f: number) { matiere.uniforms.f!.value = f },
  })
}

export function creerEtoiles(nombre: number): Points & Vivant & { ajuster(unite: number): void } {
  const g = new BufferGeometry(), places = new Float32Array(nombre * 3), tons = new Float32Array(nombre * 3), tailles = new Float32Array(nombre)
  for (let i = 0; i < nombre; i++) {
    places.set([(Math.random() - .5) * 230, (Math.random() - .5) * 150, -30 - Math.random() * 110], i * 3)
    tons.set(new Color(['#fff', '#cfd6ff', '#ffe3c4'][i % 3]).toArray(), i * 3)
    tailles[i] = Math.random() ** 5 * 3 + .9
  }
  g.setAttribute('position', new BufferAttribute(places, 3)).setAttribute('ton', new BufferAttribute(tons, 3)).setAttribute('taille', new BufferAttribute(tailles, 1))
  const matiere = new ShaderMaterial({
    uniforms: { t: { value: 0 }, e: { value: 1 } }, ...ajoutee,
    vertexShader: `attribute vec3 ton;attribute float taille;uniform float t,e;varying vec4 c;void main(){vec4 w=modelViewMatrix*vec4(position,1.);c=vec4(ton,.6+.4*sin(t*(.6+taille*.3)+position.x*9.));gl_PointSize=taille*e;gl_Position=projectionMatrix*w;}`,
    fragmentShader: `varying vec4 c;void main(){gl_FragColor=vec4(c.rgb,c.a*smoothstep(1.,.15,length(gl_PointCoord-.5)*2.));}`,
  })
  const etoiles = Object.assign(new Points(g, matiere), {
    avancer(t: number) { matiere.uniforms.t!.value = t },
    ajuster(unite: number) { matiere.uniforms.e!.value = Math.max(1, unite / 13) },
  })
  etoiles.frustumCulled = false
  return etoiles
}

/** La poussiere qu'une planete ou une lune laisse en voyageant, et l'onde de son arrivee. */
export function creerTrainee() {
  const N = 110, g = new BufferGeometry()
  const places = new Float32Array(N * 3).fill(9999), tons = new Float32Array(N * 3), vies = new Float32Array(N), tailles = new Float32Array(N)
  g.setAttribute('position', new BufferAttribute(places, 3)).setAttribute('ton', new BufferAttribute(tons, 3))
    .setAttribute('vie', new BufferAttribute(vies, 1)).setAttribute('taille', new BufferAttribute(tailles, 1))
  const matiere = new ShaderMaterial({
    uniforms: { e: { value: 1 } }, ...ajoutee,
    vertexShader: `attribute float vie,taille;attribute vec3 ton;uniform float e;varying vec4 c;void main(){vec4 w=modelViewMatrix*vec4(position,1.);c=vec4(ton,vie*vie);gl_PointSize=taille*vie*e*${DISTANCE.toFixed(1)}/-w.z;gl_Position=projectionMatrix*w;}`,
    fragmentShader: `varying vec4 c;void main(){float a=pow(max(0.,1.-length(gl_PointCoord-.5)*2.),2.2);gl_FragColor=vec4(mix(c.rgb,vec3(1.),a*a*.5),a*c.a*.42);}`,
  })
  const poussiere = new Points(g, matiere)
  poussiere.frustumCulled = false
  const onde = new Mesh(new RingGeometry(.97, 1, 96), new MeshBasicMaterial({ opacity: 0, depthTest: false, side: DoubleSide, ...ajoutee }))
  let suivant = 0, age = 9, portee = 1
  return {
    objets: [poussiere, onde],
    get finie() { return age > 1 && vies.every(v => v === 0) },
    semer(p: Vector3, couleur: Color, rayon: number) {
      for (let j = 0; j < 2; j++) {
        places.set([p.x + (Math.random() - .5) * rayon * .7, p.y + (Math.random() - .5) * rayon * .7, p.z - .4], suivant * 3)
        tons.set(couleur.toArray(), suivant * 3)
        vies[suivant] = 1
        tailles[suivant] = rayon * (.55 + Math.random() * .5)
        suivant = (suivant + 1) % N
      }
    },
    arriver(p: Vector3, couleur: Color, rayon: number) {
      onde.position.copy(p)
      onde.material.color.copy(couleur)
      portee = rayon
      age = 0
    },
    ajuster(unite: number) { matiere.uniforms.e!.value = unite * 1.5 },
    avancer(dt: number) {
      for (let j = 0; j < N; j++) vies[j] = Math.max(0, vies[j]! - dt * .95)
      for (const nom of ['position', 'ton', 'vie', 'taille']) g.getAttribute(nom).needsUpdate = true
      age += dt
      const e = Math.min(1, age / .9)
      onde.material.opacity = .7 * (1 - e) ** 2
      onde.scale.setScalar(portee * (1 + 1.1 * (1 - (1 - e) ** 3)))
    },
  }
}

/** Le fond du ciel, peint une fois par taille de fenetre. `soleil` et `taille` en unites, y vers le bas. */
export function peindreFond(rendu: WebGLRenderer, cible: WebGLRenderTarget, taille: [number, number], soleil: [number, number]) {
  const matiere = new ShaderMaterial({
    uniforms: { taille: { value: taille }, soleil: { value: soleil } }, depthTest: false,
    vertexShader: `varying vec2 p;void main(){p=uv;gl_Position=vec4(position.xy*2.,0.,1.);}`,
    fragmentShader: `varying vec2 p;uniform vec2 taille,soleil;${BRUIT}
void main(){vec2 q=vec2(p.x,1.-p.y)*taille;float r=length((q-soleil)/vec2(40.,30.));vec3 c=mix(vec3(.20,.161,.122),vec3(.031,.035,.055),smoothstep(0.,.95,r));
float n=fbm(vec3(q*.055,2.)),m=fbm(vec3(q*.12+n*3.,5.));c+=vec3(.541,.325,.094)*pow(n*m,1.6)*1.15*smoothstep(1.5,.2,r);c+=vec3(.153,.212,.369)*pow(fbm(vec3(q*.05+9.,1.)),3.)*.9;
gl_FragColor=vec4(c+(h3(vec3(p*913.7,1.))-.5)/190.,1.);}`,
  })
  rendu.setRenderTarget(cible)
  rendu.render(new Scene().add(new Mesh(plan, matiere)), new OrthographicCamera(-.5, .5, .5, -.5, 0, 1))
  rendu.setRenderTarget(null)
  matiere.dispose()
}
