import { readFile, writeFile } from 'node:fs/promises';
import { registerHooks } from 'node:module';

// MCU 0.4.0 omits the .js suffix on a few ESM imports (upstream issue #195).
// Limit the resolution fix to this package. Leave its color algorithms unchanged.
const packageRoot = new URL('.', import.meta.resolve('@material/material-color-utilities')).href;
const hooks = registerHooks({
  resolve(specifier, context, resolve) {
    if (context.parentURL?.startsWith(packageRoot) && /^\.\.?\/[\w/-]+$/.test(specifier)) {
      return resolve(specifier + '.js', context);
    }
    return resolve(specifier, context);
  }
});
const { SchemeTonalSpot, Hct, hexFromArgb, argbFromHex } = await import('@material/material-color-utilities');
hooks.deregister();

const presets = [
  ['slate', '石蓝', '#54759B'],
  ['moss', '苔绿', '#6D834B'],
  ['amber', '琥珀', '#B07D37'],
  ['plum', '梅紫', '#8A6189'],
  ['clay', '砖红', '#AF6559']
];
const roles = [
  'surface', 'surfaceDim', 'surfaceBright', 'surfaceContainerLowest', 'surfaceContainerLow',
  'surfaceContainer', 'surfaceContainerHigh', 'surfaceContainerHighest', 'onSurface', 'onSurfaceVariant',
  'outline', 'outlineVariant', 'primary', 'onPrimary', 'primaryContainer', 'onPrimaryContainer',
  'secondary', 'onSecondary', 'secondaryContainer', 'onSecondaryContainer',
  'tertiary', 'onTertiary', 'tertiaryContainer', 'onTertiaryContainer', 'error', 'onError',
  'errorContainer', 'onErrorContainer', 'inverseSurface', 'inverseOnSurface', 'scrim', 'shadow'
];

function makeScheme(seed, dark) {
  const source = Hct.fromInt(argbFromHex(seed));
  const scheme = new SchemeTonalSpot(source, dark, 0, '2025', 'phone');
  if (scheme.specVersion !== '2025') throw new Error('MCU fell back to ' + scheme.specVersion);
  return scheme;
}

function color(scheme, role) {
  const argb = scheme[role];
  if (!Number.isInteger(argb)) throw new Error('Missing color role: ' + role);
  return hexFromArgb(argb).toUpperCase();
}

const lines = ['            return new[]', '            {'];
for (const [id, name, seed] of presets) {
  const light = makeScheme(seed, false);
  const dark = makeScheme(seed, true);
  lines.push(`                new MonetPreset("${id}", "${name}", "${seed}", new[,]`, '                {');
  for (const role of roles) {
    lines.push(`                    { "${role}", "${color(light, role)}", "${color(dark, role)}" },`);
  }
  lines.push('                }),');
}
lines.push('            };');

const target = new URL('../../Colors.cs', import.meta.url);
const original = await readFile(target, 'utf8');
const begin = '            // BEGIN GENERATED PALETTES';
const end = '            // END GENERATED PALETTES';
const from = original.indexOf(begin);
const to = original.indexOf(end);
if (from < 0 || to <= from) throw new Error('Cannot locate the palette table in Colors.cs.');
const newline = original.includes('\r\n') ? '\r\n' : '\n';
const generated = original.slice(0, from) + [begin, ...lines, ''].join(newline) + original.slice(to);
if (process.argv.includes('--check')) {
  if (generated !== original) throw new Error('Colors.cs differs from the MCU output.');
  console.log(`Matched ${presets.length} seeds × 2 modes × ${roles.length} roles.`);
} else {
  await writeFile(target, generated);
}
