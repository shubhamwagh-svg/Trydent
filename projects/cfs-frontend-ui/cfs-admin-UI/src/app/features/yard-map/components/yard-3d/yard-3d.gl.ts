import { Faces, STRIDE, Tile } from './yard-3d.scene';

const FACE_VERTEX = `
attribute vec3 pos; attribute vec3 color; attribute vec2 uv; attribute vec2 size; attribute float kind;
uniform mat4 view;
varying vec3 vColor; varying vec2 vUv; varying vec2 vSize; varying float vKind;
void main() { gl_Position = view * vec4(pos, 1.0); vColor = color; vUv = uv; vSize = size; vKind = kind; }`;
/** Containers get dark edges, ribs on the steel walls and rods on the doors; all of it fades out when too fine to see. */
const FACE_FRAGMENT = `
precision highp float;
uniform float pixel; uniform float alpha;
varying vec3 vColor; varying vec2 vUv; varying vec2 vSize; varying float vKind;
float rod(float at) { return 1.0 - smoothstep(0.02, 0.05, abs(vUv.x / vSize.x - at) * vSize.x); }
void main() {
  vec3 c = vColor;
  bool wall = vKind > 0.5 && vKind < 1.5;
  bool door = vKind > 1.5;
  if (wall || door) {
    float fine = clamp(1.2 - pixel * 7.0, 0.0, 1.0);
    float edge = min(min(vUv.x, vSize.x - vUv.x), min(vUv.y, vSize.y - vUv.y));
    c *= 1.0 - 0.42 * (1.0 - smoothstep(0.05, 0.05 + max(pixel, 0.03), edge));
    if (wall) c *= 1.0 - 0.13 * fine * smoothstep(0.1, 0.2, edge) * (0.5 + 0.5 * sin(vUv.x * 21.0));
    if (door) c *= 1.0 - 0.35 * fine * max(max(rod(0.2), rod(0.36)), max(rod(0.5), max(rod(0.64), rod(0.8))));
  }
  gl_FragColor = vec4(c, alpha);
}`;
const TILE_VERTEX = `
attribute vec3 pos; attribute vec2 uv; uniform mat4 view; varying vec2 vUv;
void main() { gl_Position = view * vec4(pos, 1.0); vUv = uv; }`;
const TILE_FRAGMENT = `
precision mediump float; uniform sampler2D map; varying vec2 vUv;
void main() { gl_FragColor = vec4(texture2D(map, vUv).rgb, 1.0); }`;

/** At most this many map tiles are kept; the ones not used for longest go first. */
const KEEP_TILES = 220;

/** Draws the street map, the slots, the shadows and the containers with the graphics card. `create` gives null when the browser has no WebGL. */
export class YardGl {
  private faces: Faces | null = null;
  private readonly tiles = new Map<string, { texture: WebGLTexture | null; image: HTMLImageElement }>();
  private readonly faceBuffer: WebGLBuffer | null;
  private readonly tileBuffer: WebGLBuffer | null;
  private released = false;

  private constructor(private readonly gl: WebGLRenderingContext, private readonly face: WebGLProgram, private readonly tile: WebGLProgram, private readonly redraw: () => void) {
    this.faceBuffer = gl.createBuffer();
    this.tileBuffer = gl.createBuffer();
    gl.clearColor(0.94, 0.945, 0.95, 1);
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
  }

  /** `redraw` is called when a map tile has arrived. */
  public static create(canvas: HTMLCanvasElement, redraw: () => void): YardGl | null {
    const gl = canvas.getContext('webgl', { antialias: true, alpha: false, stencil: true });
    if (!gl) return null;
    const [face, tile] = [program(gl, FACE_VERTEX, FACE_FRAGMENT), program(gl, TILE_VERTEX, TILE_FRAGMENT)];
    return face && tile ? new YardGl(gl, face, tile, redraw) : null;
  }

  public load(faces: Faces): void {
    this.faces = faces;
    this.gl.bindBuffer(this.gl.ARRAY_BUFFER, this.faceBuffer);
    this.gl.bufferData(this.gl.ARRAY_BUFFER, faces.data, this.gl.DYNAMIC_DRAW);
  }

  /** `tiles`: coarse ones first, the finer ones cover them as they arrive. `pixel`: metres per pixel. */
  public draw(matrix: Float32Array, pixel: number, tiles: Tile[]): void {
    const { gl } = this;
    gl.viewport(0, 0, gl.drawingBufferWidth, gl.drawingBufferHeight);
    gl.disable(gl.STENCIL_TEST);
    gl.disable(gl.BLEND);
    gl.depthMask(true);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT | gl.STENCIL_BUFFER_BIT);
    gl.disable(gl.DEPTH_TEST);
    this.drawTiles(matrix, tiles);
    if (!this.faces) return;

    const { pads, shadows, solids } = this.faces;
    gl.useProgram(this.face);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.faceBuffer);
    this.attributes(this.face, [['pos', 3], ['color', 3], ['uv', 2], ['size', 2], ['kind', 1]], STRIDE);
    gl.uniformMatrix4fv(gl.getUniformLocation(this.face, 'view'), false, matrix);
    gl.uniform1f(gl.getUniformLocation(this.face, 'pixel'), pixel);
    const alpha = gl.getUniformLocation(this.face, 'alpha');
    gl.uniform1f(alpha, 1);
    gl.drawArrays(gl.TRIANGLES, 0, pads);
    // Shadows: every pixel is darkened once, however many shadows fall on it.
    gl.enable(gl.BLEND);
    gl.enable(gl.STENCIL_TEST);
    gl.stencilFunc(gl.EQUAL, 0, 0xff);
    gl.stencilOp(gl.KEEP, gl.KEEP, gl.INCR);
    gl.uniform1f(alpha, 0.2);
    gl.drawArrays(gl.TRIANGLES, pads, shadows);
    gl.disable(gl.STENCIL_TEST);
    gl.disable(gl.BLEND);
    gl.uniform1f(alpha, 1);
    // Only the stacks and walls hide each other; the ground never hides the lower half of a stack.
    gl.enable(gl.DEPTH_TEST);
    gl.drawArrays(gl.TRIANGLES, pads + shadows, solids);
  }

  /** Browsers allow only a few WebGL drawings at a time: give this one back. */
  public release(): void {
    this.released = true;
    this.tiles.clear();
    this.gl.getExtension('WEBGL_lose_context')?.loseContext();
  }

  private drawTiles(matrix: Float32Array, tiles: Tile[]): void {
    const { gl } = this;
    gl.useProgram(this.tile);
    gl.uniformMatrix4fv(gl.getUniformLocation(this.tile, 'view'), false, matrix);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.tileBuffer);
    this.attributes(this.tile, [['pos', 3], ['uv', 2]], 5);
    for (const t of tiles) {
      const texture = this.texture(t);
      if (!texture) continue;
      const [a, b, c, d] = t.corners;
      gl.bindTexture(gl.TEXTURE_2D, texture);
      gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([...a, 0, 0, ...b, 1, 0, ...c, 1, 1, ...a, 0, 0, ...c, 1, 1, ...d, 0, 1]), gl.STREAM_DRAW);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
    }
    while (this.tiles.size > KEEP_TILES) {
      const [key, old] = this.tiles.entries().next().value!;
      gl.deleteTexture(old.texture);
      this.tiles.delete(key);
    }
  }

  /** The picture of a tile, null until it has arrived. */
  private texture(t: Tile): WebGLTexture | null {
    const known = this.tiles.get(t.key);
    if (known) {
      this.tiles.delete(t.key); // last used goes to the end
      this.tiles.set(t.key, known);
      return known.texture;
    }
    const image = new Image();
    const entry = { texture: null as WebGLTexture | null, image };
    this.tiles.set(t.key, entry);
    image.crossOrigin = 'anonymous';
    image.onload = () => {
      if (this.released || this.tiles.get(t.key) !== entry) return;
      const { gl } = this;
      entry.texture = gl.createTexture();
      gl.bindTexture(gl.TEXTURE_2D, entry.texture);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, image);
      gl.generateMipmap(gl.TEXTURE_2D);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
      this.redraw();
    };
    image.src = t.url;
    return null;
  }

  private attributes(p: WebGLProgram, list: [string, number][], stride: number): void {
    const { gl } = this;
    for (let i = 0; i < 5; i++) gl.disableVertexAttribArray(i);
    let at = 0;
    for (const [name, n] of list) {
      const place = gl.getAttribLocation(p, name);
      gl.enableVertexAttribArray(place);
      gl.vertexAttribPointer(place, n, gl.FLOAT, false, stride * 4, at * 4);
      at += n;
    }
  }
}

function program(gl: WebGLRenderingContext, vertex: string, fragment: string): WebGLProgram | null {
  const p = gl.createProgram();
  if (!p) return null;
  for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]] as const) {
    const shader = gl.createShader(type)!;
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    gl.attachShader(p, shader);
  }
  gl.linkProgram(p);
  return gl.getProgramParameter(p, gl.LINK_STATUS) ? p : null;
}
