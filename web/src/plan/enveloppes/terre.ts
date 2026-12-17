// LA TERRE DE « LA LIGNE DU JOUR » (/draft conv-2693, le fond de la proposition 4) : l'Europe vue de haut, en photos NASA (nuit, jour,
// nuages), l'air calcule par diffusion (d'ou les oranges de l'aube), et la ligne du jour qui avance vers l'ouest a mesure que les
// enveloppes sont traitees. Porte de la maquette (conv-2693, t7/terre5.js) : son shader, sa table des villes, sa vue et sa lumiere.
//
// Le globe est peint en plein cadre par son seul shader, avant la scene des enveloppes :
//   rendu.render(terre.scene, terre.camera); rendu.clearDepth(); rendu.render(scene, camera)
//
// LES COULEURS : la page coupe la conversion de couleurs de three.js (voir l'en-tete d'objets.ts). Ce shader n'en depend pas : ses
// photos sont lues brutes (NoColorSpace, il les linearise lui-meme), et il ecrit ses couleurs telles qu'a l'ecran (gamma et
// tonalite compris), sans passer par three.js. Seules les couleurs de `lumiere`, pour le papier, se convertissent (lin d'objets.ts).

import { LinearFilter, LinearMipmapLinearFilter, Matrix3, Mesh, NoColorSpace, PerspectiveCamera, PlaneGeometry, Scene, ShaderMaterial, TextureLoader, Vector2, Vector3 } from 'three'

/** Les trois photos, projetees autour de l'Europe (conv-2693, t6/images.py), dans wwwroot/fonds/ : la page les sert sous https://rigv3.example/fonds/. */
export const IMAGES_TERRE = { nuit: 'fonds/enveloppes-terre-nuit.webp', jour: 'fonds/enveloppes-terre-jour.webp', nuages: 'fonds/enveloppes-terre-nuages.webp' }
export type ImagesTerre = typeof IMAGES_TERRE

/** La lumiere qui tombe sur le papier : le soleil (couleur, force), le ciel et le sol d'une HemisphereLight, et sa force (diffus). */
export interface LumiereTerre {
  soleil: string
  force: number
  ciel: string
  sol: string
  diffus: number
  /** Le soleil vu du papier, de -1 (a gauche) a 1 (a droite) : dans cette vue, il n'est pas a l'ecran et eclaire un peu de droite. */
  cote: number
}

export interface Terre {
  scene: Scene
  camera: PerspectiveCamera
  /** Les trois photos sont arrivees. */
  prete(): boolean
  /** La largeur du panneau sur sa hauteur. */
  mesurer(ratio: number): void
  /** La part des enveloppes traitees, de 0 a 1 (bornee) ; `net` : la ligne du jour y saute, sans glisser. */
  part(j: number, net?: boolean): void
  /** La ville que l'aube atteint ; vide une fois le jour passe sur toute l'Europe. */
  ville(): string
  /** Une enveloppe vient d'etre cachetee en (x, y) du panneau, de 0 a 1, y vers le bas : une onde court sur la Terre. */
  frapper(x: number, y: number, t: number): void
  /** L'eclat de lumiere qui suit un cachet, a ajouter aux forces de `lumiere` : force x (1 + 1,5 eclat), diffus x (1 + 0,9 eclat). */
  eclat(): number
  /** `t` : les secondes ; `sourisX`, `sourisY` : la souris de -1 a 1 depuis le centre du panneau, y vers le haut. */
  avancer(t: number, dt: number, sourisX: number, sourisY: number): void
  lumiere: LumiereTerre
  detruire(): void
}

const rad = Math.PI / 180, borne = (x: number, a = 0, b = 1) => Math.max(a, Math.min(b, x))
const lieu = (la: number, lo: number) => new Vector3(Math.cos(la * rad) * Math.cos(lo * rad), Math.cos(la * rad) * Math.sin(lo * rad), Math.sin(la * rad))
/** Le centre des photos et ses axes : la projection de t6/images.py, que `carte` defait dans le shader. */
const CE = lieu(46, 12), EST = new Vector3(-Math.sin(12 * rad), Math.cos(12 * rad), 0), NORD = new Vector3().crossVectors(CE, EST), g3 = (v: Vector3) => `vec3(${v.toArray().map((x) => x.toFixed(6)).join(',')})`
/** L'epaisseur de l'air (en rayons de Terre, inverse) et sa diffusion par couleur. */
const X = 300, BX = [.056, .138, .292]

const COMMUN = `precision highp float;uniform float t,cote,k,foc,expo,eclaire,vil,etoiles;uniform vec2 s,kp,dec,qs,nua;uniform vec3 ro,jour,vsol,sc;uniform mat3 cam;
float h1(vec2 p){p=fract(p*vec2(123.34,456.21));p+=dot(p,p+45.32);return fract(p.x*p.y);}
float n2(vec2 x){vec2 i=floor(x),f=fract(x);f=f*f*(3.-2.*f);return mix(mix(h1(i),h1(i+vec2(1,0)),f.x),mix(h1(i+vec2(0,1)),h1(i+vec2(1,1)),f.x),f.y);}
float sq(float x){return x*x;}
float fbm(vec2 p){float a=.5,r=0.;for(int i=0;i<4;i++){r+=a*n2(p);p=p*2.03+vec2(7.1,3.7);a*=.5;}return r;}`

const GLOBE = `${COMMUN}uniform sampler2D N,D,C;varying vec2 p;
const float X=${X}.;const vec3 BR=vec3(.046,.108,.265),BX=vec3(${BX});const float RA=1.+9./X;
vec2 carte(vec3 P){vec2 d=vec2(dot(P,${g3(EST)}),dot(P,${g3(NORD)}));float m=length(d),s=atan(m,dot(P,${g3(CE)}))/1.745329;return .5+.675*s/(s+.35)*d/max(m,1e-5);}
float chap(float h,float mu){float x=X+h,c=sqrt(1.5708*x);if(mu>=0.)return c/(c*mu+1.)*exp(-h);float x0=x*sqrt(max(0.,1.-mu*mu));return min(1e4,2.*sqrt(1.5708*x0)*exp(min(8.,X-x0))-c/(1.-c*mu)*exp(-h));}
vec3 tourne(vec3 P){return vec3(P.x*nua.x-P.y*nua.y,P.x*nua.y+P.y*nua.x,P.z);}
vec3 air(vec3 rd,float a,float b,float gi,out vec3 tr){float dt=(b-a)/12.;vec3 od=vec3(0.),L=vec3(0.);
for(int i=0;i<12;i++){vec3 P=ro+rd*(a+(float(i)+gi)*dt);float r=length(P),h=(r-1.)*X,d=exp(-h)*dt*X;L+=d*exp(-(od+BX*(d*.5+chap(h,dot(P,jour)/r))));od+=BX*d;}tr=exp(-od);return L;}
void main(){vec2 q=vec2((p.x-.5)*cote,p.y-.5),e=q-dec;vec3 rd=normalize(cam*vec3(e,foc));float gi=.2+.6*h1(gl_FragCoord.xy);
float b=dot(ro,rd),c2=dot(ro,ro),d2=c2-b*b,d=b<0.?sqrt(max(0.,d2)):9.,px=min(fwidth(d)*.8,.006)+1e-5,couv=b<0.?smoothstep(1.+px,1.-px,d):0.;
vec3 tr=vec3(1.),L=vec3(0.),col=vec3(0.);
if(b<0.&&d<RA){float m=sqrt(max(0.,RA*RA-d2)),ta=max(0.,-b-m),tb=d<1.?-b-sqrt(max(0.,1.-d2)):-b+m;L=air(rd,ta,tb,gi,tr);}
float co=dot(rd,vsol),phR=.75*(1.+co*co),phM=.0119*.43/pow(max(.02,1.57-1.5*co),1.5)*6.;
vec3 air_=L*(BR*phR*.9+vec3(.02)*phM)*eclaire;float jr=0.,muj=0.;
// Le ciel : les etoiles, puis le soleil.
if(couv<1.){vec3 a=abs(rd);vec2 w=a.z>a.x&&a.z>a.y?rd.xy/a.z:a.x>a.y?rd.yz/a.x:rd.xz/a.y;vec2 g=w*95.,ig=floor(g);float al=h1(ig+3.1),et=step(.905,al)*step(max(abs(w.x),abs(w.y)),.985);vec2 o=fract(g)-.5-(vec2(h1(ig+9.7),h1(ig+5.3))-.5)*.7;
float gr=h1(ig+1.7);gr=gr*gr*gr;float pt=exp(-dot(o,o)*mix(260.,70.,gr))*(.25+1.6*gr)*(.75+.25*sin(t*(1.+3.*al)+al*60.));vec3 te=mix(vec3(.70,.82,1.),vec3(1.,.86,.68),h1(ig+7.7));
float vl=fbm(rd.xy*2.6+rd.z*1.9+4.),lac=sq(smoothstep(.34,.80,vl));col+=(te*et*pt*1.25+vec3(.16,.24,.62)*lac*.028)*tr*etoiles;}
{float r=length(q-qs);col+=sc*smoothstep(.0150,.0095,r)*14.*(1.-couv);}
if(couv>0.){vec3 P=normalize(ro+rd*(-b-sqrt(max(0.,1.-d2))));float mu=dot(P,jour);vec2 u=carte(P);muj=mu;jr=couv*smoothstep(-.15,.015,mu);
vec3 Pt=tourne(normalize(ro+rd*(-b-sqrt(max(0.,1.0072-d2)))));float n0=texture2D(C,carte(Pt)).r,gn=fbm(Pt.yz*70.+Pt.x*40.),nu=smoothstep(.05,.80,n0*(.62+.76*gn)+.10*n0);
vec3 vs=normalize(jour-P*mu+1e-5);float om=smoothstep(.05,.80,texture2D(C,carte(tourne(normalize(P+vs*.0075/max(mu,.22))))).r);
vec3 te=texture2D(D,u).rgb;te=mix(te,max(vec3(0.),te+(te-texture2D(D,u,2.).rgb)*.7),.8);te*=te;te=mix(vec3(dot(te,vec3(.3,.59,.11))),te,1.12);
vec3 so=exp(-BX*chap(0.,mu)),sn=exp(-BX*chap(.9,mu+.012));float dif=max(0.,mu);
vec3 ci=vec3(.10,.17,.34)*smoothstep(-.12,.35,mu);
vec3 g=te*(so*dif*3.1*(1.-.62*om)+ci)*1.75;
vec3 tb=texture2D(D,u,2.5).rgb;float eau=smoothstep(.02,.16,tb.b-tb.r*1.08),sp=max(0.,dot(reflect(rd,P),jour));g+=so*eau*(1.-.8*om)*(pow(sp,220.)*3.2+pow(sp,30.)*.50)*smoothstep(-.02,.06,mu);
vec3 nc=sn*(smoothstep(-.05,.45,mu)*1.9+.10*smoothstep(-.06,.02,mu))*(1.-.45*smoothstep(0.,.5,om-nu))+ci*.9;g=mix(g,nc*.9,nu*.93);
float obs=smoothstep(.10,-.10,mu);g+=(te*vec3(.16,.24,.50)*.16+vec3(.0012,.0022,.0060)+nu*vec3(.005,.008,.017))*obs;
float li=texture2D(N,u).r,ha=texture2D(N,u,3.2).r,hb=texture2D(N,u,5.).r,sc2=.80+.45*n2(P.xy*2600.+vec2(P.z*900.,t*1.3));
g+=(vec3(1.,.60,.24)*(li*1.15+ha*.60)+vec3(1.,.90,.72)*li*li*1.9+vec3(1.,.46,.16)*hb*.24)*sc2*obs*(1.-.80*nu)*vil;
{float on=exp(-sq((length(q-kp)-k*1.1)*7.))*exp(-k*1.5);g+=on*(li*vec3(1.,.8,.45)*3.+vec3(.10,.065,.02));}
col=mix(col,g*tr,couv);}
col+=air_*mix(vec3(1.),min(1.,1.75/eclaire)*mix(vec3(1.25,.80,.62),vec3(1.),smoothstep(.0,.16,muj)),jr);
// L'eblouissement : un halo serre, un voile large, quelques branches, et la lueur qui court le long de l'horizon.
{vec2 w=q-qs;float r=length(w),a=atan(w.y,w.x),de=d-1.,voi=mix(1.,.35,couv);
col+=sc*voi*(exp(-r*150.)*12.+exp(-r*55.)*3.+vec3(1.,.90,.74)*exp(-r*15.)*.55)+vec3(.30,.46,1.)*dot(sc,vec3(.33))*voi*exp(-r*4.2)*.085+sc*(pow(abs(cos(a*3.+.5+s.x*.06)),130.)+.55*pow(abs(cos(a*4.+1.3-s.x*.04)),90.))*exp(-r*8.5)*.32*voi*vec3(1.,.92,.80);
col+=vec3(.35,.60,1.)*exp(-abs(de)*260.)*exp(-r*3.2)*dot(sc,vec3(.33))*(.35+1.2*exp(-k*1.6));}
col*=expo;col=1.-exp(-col);col=pow(col,vec3(1./2.2));col=mix(col,col*col*(3.-2.*col),.28);
col*=1.-.20*smoothstep(.55,1.10,length((p-.5)*vec2(1.5,1.35)));col+=(h1(gl_FragCoord.xy+.5)-.5)/170.;gl_FragColor=vec4(col,1.);}`

/**
 * La vue : `ou` le point survole (latitude, longitude), `alt` l'altitude (1 = un rayon de Terre), `az` et `bas` le regard en degres,
 * `foc` la focale, `nua` l'angle de depart des nuages ; `expo` la pose, `eclaire` la force de l'air.
 */
const VUE = { ou: [38.5, 7] as const, alt: .62, az: 6, bas: 76, foc: 1.15, nua: -18, expo: .95, eclaire: 6 }
/** La lumiere sur le papier : couleur et force du soleil, ciel, sol, force du ciel. */
const LUMIERE: LumiereTerre = { soleil: '#fff3e2', force: 2.6, ciel: '#edf2ff', sol: '#5a6678', diffus: 1.3, cote: .3 }
/** Le jour atteint ces villes, d'est en ouest : le meridien ou se tient l'aube. La derniere, au large, n'est plus en Europe. */
export const VILLES: readonly (readonly [number, string])[] = [
  [30.5, 'Kiev'], [26.1, 'Bucarest'], [21, 'Varsovie'], [16.4, 'Vienne'], [12.5, 'Rome'], [9.2, 'Milan'], [5.7, 'Grenoble'], [2.35, 'Paris'], [-19, ''],
]
const etape = (j: number) => VILLES[Math.min(VILLES.length - 1, Math.round(j * (VILLES.length - 1)))]!

export function creerTerre(images: ImagesTerre): Terre {
  const scene = new Scene(), camera = new PerspectiveCamera(), charge = new TextureLoader(), plan = new PlaneGeometry(2, 2), val = <T>(v: T) => ({ value: v })
  const carte = (adresse: string) => {
    const x = charge.load(adresse, undefined, undefined, () => console.error(`La Terre des enveloppes : ${adresse} ne se charge pas.`))
    x.colorSpace = NoColorSpace
    x.generateMipmaps = true
    x.minFilter = LinearMipmapLinearFilter
    x.magFilter = LinearFilter
    x.anisotropy = 8
    return x
  }
  const cartes = { N: carte(images.nuit), D: carte(images.jour), C: carte(images.nuages) }
  const u = {
    t: val(0), cote: val(1.6), k: val(99), s: val(new Vector2()), kp: val(new Vector2()), foc: val(VUE.foc), expo: val(VUE.expo), eclaire: val(VUE.eclaire), vil: val(1), etoiles: val(1),
    dec: val(new Vector2()), qs: val(new Vector2(9, 9)), nua: val(new Vector2(1, 0)), ro: val(new Vector3()), jour: val(new Vector3(1, 0, 0)), vsol: val(new Vector3(1, 0, 0)),
    sc: val(new Vector3()), cam: val(new Matrix3()), N: val(cartes.N), D: val(cartes.D), C: val(cartes.C),
  }
  const matiere = new ShaderMaterial({ depthTest: false, depthWrite: false, uniforms: u, vertexShader: 'varying vec2 p;void main(){p=uv;gl_Position=vec4(position.xy,0.,1.);}', fragmentShader: GLOBE })
  const monde = new Mesh(plan, matiere)
  monde.frustumCulled = false
  scene.add(monde)

  let dernier = -99, jVise = 0, ls = etape(0)[0]
  const r = new Vector3(), up = new Vector3(), f = new Vector3(), U = new Vector3(), H = new Vector3(), Ee = new Vector3(), Nn = new Vector3()
  /** Le regard : un survol lent au-dessus du point, que la souris incline un peu. */
  function viser(t: number, sx: number, sy: number) {
    const [la, lo] = VUE.ou, P = lieu(la + .35 * Math.sin(t * .031), lo + .9 * Math.sin(t * .023)), az = (VUE.az + sx * 1.1) * rad, bas = (VUE.bas - sy * .8) * rad
    U.copy(P); Ee.set(-Math.sin(lo * rad), Math.cos(lo * rad), 0); Ee.addScaledVector(U, -Ee.dot(U)).normalize(); Nn.crossVectors(U, Ee)
    H.copy(Nn).multiplyScalar(Math.cos(az)).addScaledVector(Ee, Math.sin(az)); f.copy(H).multiplyScalar(Math.cos(bas)).addScaledVector(U, -Math.sin(bas)).normalize()
    r.crossVectors(H, U).normalize(); up.crossVectors(r, f)
    u.ro.value.copy(P).multiplyScalar(1 + VUE.alt); u.cam.value.set(r.x, up.x, f.x, r.y, up.y, f.y, r.z, up.z, f.z)
  }
  /** Le soleil eclaire tout ce qui est a l'est du meridien de l'aube `ls`. */
  function eclairer() {
    const s = (ls + 90) * rad
    u.jour.value.set(Math.cos(s), Math.sin(s), .04).normalize()
    u.vsol.value.copy(u.jour.value)
  }
  return {
    scene, camera, lumiere: { ...LUMIERE },
    prete: () => Object.values(cartes).every((c) => Boolean(c.image)),
    mesurer(ratio) { u.cote.value = ratio },
    part(j, net = false) {
      jVise = Number.isFinite(j) ? borne(j) : 0
      if (net) ls = etape(jVise)[0]
    },
    ville: () => etape(jVise)[1],
    frapper(x, y, t) { u.kp.value.set((x - .5) * u.cote.value, .5 - y); dernier = t },
    eclat: () => .12 * Math.exp(-u.k.value * 2),
    avancer(t, dt, sourisX, sourisY) {
      u.t.value = t; u.s.value.set(sourisX, sourisY); u.k.value = Math.min(99, t - dernier)
      ls += (etape(jVise)[0] - ls) * (1 - Math.exp(-dt * 1.3))
      viser(t, sourisX, sourisY); eclairer()
      const a = (VUE.nua + t * .012) * rad
      u.nua.value.set(Math.cos(a), Math.sin(a))
    },
    detruire() {
      monde.removeFromParent()
      matiere.dispose()
      plan.dispose()
      for (const c of Object.values(cartes)) c.dispose()
    },
  }
}
