<#
.SYNOPSIS
    Genera el juego de ficheros de prueba de las importaciones de DPI (maestro de artículos en Excel y RowData en CSV).

.DESCRIPTION
    Todos los datos son sintéticos y la generación es determinista (misma semilla => mismos ficheros, byte a byte).
    Sin dependencias externas: los .xlsx se escriben a mano (XML de OpenXML empaquetado con System.IO.Compression) y
    los .csv con StreamWriter en streaming.
    Ver LEEME.md para el uso de cada fichero y el resultado esperado al importarlo.

.PARAMETER Salida
    Carpeta donde se generan los ficheros (por defecto, la carpeta del script).
.PARAMETER FilasRowData
    Líneas de datos de RowData_01_valido_grande.csv (por defecto 1.000.000).
.PARAMETER Articulos
    Artículos de Maestro_01_valido.xlsx (por defecto 800; 40 familias; incluye 10 artículos especiales).
.PARAMETER Semilla
    Semilla del generador pseudoaleatorio (por defecto 20261223).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Generar-DatosPrueba.ps1
#>
[CmdletBinding()]
param(
    [string]$Salida = $PSScriptRoot,
    [ValidateRange(1, 50000000)][int]$FilasRowData = 1000000,
    [ValidateRange(400, 4000)][int]$Articulos = 800,
    [int]$Semilla = 20261223
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression

$reloj = [System.Diagnostics.Stopwatch]::StartNew()
# En Windows PowerShell 5.1 $PSScriptRoot puede llegar vacío al valor por defecto del parámetro.
if (-not $Salida) { $Salida = Split-Path -Parent $MyInvocation.MyCommand.Path }
$null = New-Item -ItemType Directory -Force -Path $Salida
$Salida = (Resolve-Path $Salida).Path

$Inv = [System.Globalization.CultureInfo]::InvariantCulture
$Utf8SinBom = New-Object System.Text.UTF8Encoding($false)
$Utf8ConBom = New-Object System.Text.UTF8Encoding($true)
$Ansi = [System.Text.Encoding]::GetEncoding(1252)
$Utf16ConBom = New-Object System.Text.UnicodeEncoding($false, $true)
$CabeceraCsv = 'Dia pedido;Pedido;CodProd;Unidades'
$Resumen = New-Object System.Collections.Generic.List[object]
# Fecha fija en las entradas del zip: los .xlsx salen idénticos byte a byte en cada generación.
$FechaZip = New-Object System.DateTimeOffset(2023, 1, 1, 0, 0, 0, [System.TimeSpan]::Zero)

function Ruta([string]$nombre) { return [System.IO.Path]::Combine($Salida, $nombre) }

function Anotar([string]$fichero, [string]$tipo, [string]$contenido) {
    $bytes = (Get-Item -LiteralPath (Ruta $fichero)).Length
    $Resumen.Add([pscustomobject]@{ Fichero = $fichero; Tipo = $tipo; Bytes = $bytes; Contenido = $contenido })
}

# =====================================================================================================================
# XLSX escrito a mano
# =====================================================================================================================

# Hoja: nombre y filas (object[]; $null = celda vacía; string => texto en línea; número => celda numérica).
function Nueva-Hoja([string]$nombre) {
    return [pscustomobject]@{ Nombre = $nombre; Filas = (New-Object System.Collections.Generic.List[object]) }
}

function Agregar-Fila($hoja, [object[]]$valores) { $hoja.Filas.Add($valores) }

function Letras([int]$columna) {
    # 0 -> A, 25 -> Z, 26 -> AA
    $s = ''
    $n = $columna + 1
    while ($n -gt 0) { $r = ($n - 1) % 26; $s = [char](65 + $r) + $s; $n = [int][math]::Floor(($n - 1) / 26) }
    return $s
}

function Escribir-Entrada($zip, [string]$nombre, [string]$texto) {
    $entrada = $zip.CreateEntry($nombre, [System.IO.Compression.CompressionLevel]::Optimal)
    $entrada.LastWriteTime = $FechaZip
    $w = New-Object System.IO.StreamWriter($entrada.Open(), $Utf8SinBom)
    try { $w.Write($texto) } finally { $w.Dispose() }
}

function Escribir-Xlsx([string]$nombreFichero, [object[]]$hojas) {
    $ns = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main'
    $nsR = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships'
    $decl = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' + "`r`n"
    $fs = [System.IO.File]::Open((Ruta $nombreFichero), [System.IO.FileMode]::Create)
    $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $ct = New-Object System.Text.StringBuilder
        [void]$ct.Append($decl).Append('<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">')
        [void]$ct.Append('<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>')
        [void]$ct.Append('<Default Extension="xml" ContentType="application/xml"/>')
        [void]$ct.Append('<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>')
        [void]$ct.Append('<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>')
        for ($i = 1; $i -le $hojas.Count; $i++) {
            [void]$ct.Append('<Override PartName="/xl/worksheets/sheet' + $i + '.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>')
        }
        [void]$ct.Append('</Types>')
        Escribir-Entrada $zip '[Content_Types].xml' $ct.ToString()

        Escribir-Entrada $zip '_rels/.rels' ($decl + '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">' +
            '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>' +
            '</Relationships>')

        $wb = New-Object System.Text.StringBuilder
        [void]$wb.Append($decl).Append('<workbook xmlns="' + $ns + '" xmlns:r="' + $nsR + '"><sheets>')
        $rels = New-Object System.Text.StringBuilder
        [void]$rels.Append($decl).Append('<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">')
        for ($i = 1; $i -le $hojas.Count; $i++) {
            $nombreHoja = [System.Security.SecurityElement]::Escape($hojas[$i - 1].Nombre)
            [void]$wb.Append('<sheet name="' + $nombreHoja + '" sheetId="' + $i + '" r:id="rId' + $i + '"/>')
            [void]$rels.Append('<Relationship Id="rId' + $i + '" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet' + $i + '.xml"/>')
        }
        [void]$wb.Append('</sheets></workbook>')
        [void]$rels.Append('<Relationship Id="rId' + ($hojas.Count + 1) + '" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>')
        [void]$rels.Append('</Relationships>')
        Escribir-Entrada $zip 'xl/workbook.xml' $wb.ToString()
        Escribir-Entrada $zip 'xl/_rels/workbook.xml.rels' $rels.ToString()

        # Estilos mínimos: xf 0 = General, xf 1 = Texto (@) para las celdas de texto.
        Escribir-Entrada $zip 'xl/styles.xml' ($decl + '<styleSheet xmlns="' + $ns + '">' +
            '<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>' +
            '<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>' +
            '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>' +
            '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>' +
            '<cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>' +
            '<xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs>' +
            '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>' +
            '</styleSheet>')

        for ($i = 1; $i -le $hojas.Count; $i++) {
            $hoja = $hojas[$i - 1]
            $entrada = $zip.CreateEntry('xl/worksheets/sheet' + $i + '.xml', [System.IO.Compression.CompressionLevel]::Optimal)
            $entrada.LastWriteTime = $FechaZip
            $w =New-Object System.IO.StreamWriter($entrada.Open(), $Utf8SinBom, 65536)
            try {
                $w.Write($decl + '<worksheet xmlns="' + $ns + '" xmlns:r="' + $nsR + '">')
                if ($hoja.Filas.Count -eq 0) { $w.Write('<sheetData/>') }
                else {
                    $w.Write('<sheetData>')
                    $sb = New-Object System.Text.StringBuilder
                    $maxCol = 0
                    foreach ($f in $hoja.Filas) { if ($f.Count -gt $maxCol) { $maxCol = $f.Count } }
                    $letras = @(for ($c = 0; $c -lt $maxCol; $c++) { Letras $c })
                    $r = 0
                    foreach ($fila in $hoja.Filas) {
                        $r++
                        [void]$sb.Append('<row r="').Append($r).Append('">')
                        for ($c = 0; $c -lt $fila.Count; $c++) {
                            $v = $fila[$c]
                            if ($null -eq $v) { continue }
                            $ref = $letras[$c] + $r
                            if ($v -is [string]) {
                                [void]$sb.Append('<c r="').Append($ref).Append('" s="1" t="inlineStr"><is><t xml:space="preserve">')
                                [void]$sb.Append([System.Security.SecurityElement]::Escape($v)).Append('</t></is></c>')
                            }
                            else {
                                $num = if ($v -is [double]) { $v.ToString('R', $Inv) } else { ([System.IFormattable]$v).ToString($null, $Inv) }
                                [void]$sb.Append('<c r="').Append($ref).Append('"><v>').Append($num).Append('</v></c>')
                            }
                        }
                        [void]$sb.Append('</row>')
                        if ($sb.Length -gt 1048576) { $w.Write($sb.ToString()); [void]$sb.Clear() }
                    }
                    $w.Write($sb.ToString())
                    $w.Write('</sheetData>')
                }
                $w.Write('</worksheet>')
            }
            finally { $w.Dispose() }
        }
    }
    finally {
        $zip.Dispose()
        $fs.Dispose()
    }
}

# =====================================================================================================================
# Catálogo sintético: 40 familias x 5 artículos base x 4 variantes = 20 descripciones por familia
# =====================================================================================================================
$Familias = @(
    'Tornillería|Tornillo M6 galvanizado;Tornillo M8 inoxidable;Tuerca M6 zincada;Arandela plana 6 mm;Tirafondo hexagonal 8 mm|caja 100 uds;caja 500 uds;bolsa 50 uds;blíster 10 uds'
    'Pesca|Caña telescópica;Carrete de spinning;Sedal de nailon;Anzuelos con arponcillo;Señuelo de vinilo|modelo básico;modelo profesional;serie mar;serie río'
    'Jardinería|Manguera de riego;Tijera de podar;Azada de jardín;Regadera de plástico;Sustrato universal|tamaño pequeño;tamaño mediano;tamaño grande;tamaño XL'
    'Pinturas|Pintura plástica blanca;Esmalte sintético;Barniz para madera;Imprimación antióxido;Pintura de pizarra|bote 750 ml;bote 4 l;bote 15 l;spray 400 ml'
    'Electricidad|Cable unipolar 1,5 mm;Enchufe schuko;Interruptor de superficie;Regleta de 6 tomas;Cinta aislante|color blanco;color negro;color gris;color azul'
    'Iluminación|Bombilla LED E27;Bombilla LED GU10;Tubo LED T8;Foco proyector LED;Tira LED adhesiva|luz cálida;luz neutra;luz fría;luz día'
    'Fontanería|Grifo monomando;Llave de paso;Codo de cobre;Tubo multicapa;Sifón de lavabo|1/2 pulgada;3/4 pulgada;1 pulgada;16 mm'
    'Herramienta manual|Martillo de carpintero;Destornillador plano;Alicate universal;Llave inglesa;Sierra de arco|gama básica;gama profesional;mango ergonómico;edición compacta'
    'Herramienta eléctrica|Taladro percutor;Atornillador a batería;Amoladora angular;Lijadora orbital;Sierra de calar|18 V;12 V;con maletín;sin batería'
    'Ferretería|Candado de latón;Bisagra de cazoleta;Cerradura de embutir;Pomo de puerta;Cerrojo de seguridad|30 mm;40 mm;50 mm;60 mm'
    'Menaje|Sartén antiadherente;Cacerola de acero;Olla exprés;Cazo de inducción;Paellera esmaltada|20 cm;24 cm;28 cm;32 cm'
    'Limpieza|Fregona de microfibra;Escoba de exterior;Bayeta multiusos;Cubo con escurridor;Recogedor con mango|color azul;color verde;color rojo;color amarillo'
    'Droguería|Lejía perfumada;Detergente líquido;Suavizante concentrado;Lavavajillas a mano;Limpiacristales|1 l;2 l;3 l;5 l'
    'Alimentación|Piña en almíbar;Aceitunas rellenas;Atún en aceite de oliva;Espárragos blancos;Melocotón en almíbar|lata 250 g;lata 500 g;lata 1 kg;pack de 3 latas'
    'Bebidas|Agua mineral;Zumo de naranja;Refresco de limón;Té frío al limón;Bebida isotónica|botella 330 ml;botella 500 ml;botella 1,5 l;pack de 6'
    'Panadería|Pan de molde integral;Picos de pan;Tostadas de trigo;Magdalenas caseras;Bizcocho de yogur|paquete 200 g;paquete 400 g;paquete familiar;formato ahorro'
    'Lácteos|Leche semidesnatada;Yogur natural;Queso manchego curado;Mantequilla sin sal;Nata para montar|200 g;500 g;1 kg;pack ahorro'
    'Papelería|Cuaderno de espiral;Bolígrafo de gel;Carpeta de anillas;Archivador de palanca;Rotulador fluorescente|modelo escolar;modelo oficina;pack de 5;pack de 10'
    'Informática|Ratón inalámbrico;Teclado en español con Ñ;Memoria USB;Disco SSD;Cable HDMI|modelo básico;modelo avanzado;color negro;color blanco'
    'Telefonía|Funda de silicona;Protector de pantalla;Cargador rápido USB-C;Auriculares con micrófono;Soporte de coche|color negro;color blanco;color azul;color rosa'
    'Juguetería|Muñeco articulado;Puzle de 500 piezas;Pelota de fútbol;Coche teledirigido;Juego de construcción|edición clásica;edición especial;para 3 años;para 6 años'
    'Deporte|Balón de baloncesto;Raqueta de pádel;Esterilla de yoga;Mancuerna de vinilo;Cuerda de saltar|talla S;talla M;talla L;talla única'
    'Camping|Tienda de campaña;Saco de dormir;Linterna frontal;Hornillo de gas;Nevera portátil|1 persona;2 personas;4 personas;edición ligera'
    'Textil hogar|Sábana bajera;Toalla de baño;Mantel antimanchas;Cortina opaca;Cojín decorativo|90 cm;135 cm;150 cm;180 cm'
    'Baño|Cortina de ducha;Alfombrilla antideslizante;Jabonera de cerámica;Escobillero de acero;Espejo de aumento|color blanco;color gris;color beis;color negro'
    'Cocina|Cuchillo cebollero;Tabla de cortar;Rallador de acero;Abrelatas manual;Colador de malla|modelo básico;modelo profesional;18 cm;24 cm'
    'Mascotas|Pienso para perro adulto;Arena para gato;Comedero de acero;Correa extensible;Juguete mordedor|1 kg;3 kg;10 kg;formato ahorro'
    'Automóvil|Aceite de motor 5W30;Líquido limpiaparabrisas;Escobilla limpiaparabrisas;Ambientador de coche;Cable de arranque|1 l;5 l;modelo básico;modelo premium'
    'Climatización|Ventilador de pie;Calefactor cerámico;Radiador de aceite;Deshumidificador;Termostato digital|1000 W;1500 W;2000 W;2500 W'
    'Seguridad|Guantes de nitrilo;Gafas de protección;Casco de obra;Mascarilla FFP2;Botas de seguridad|talla S;talla M;talla L;talla XL'
    'Construcción|Cemento cola;Yeso de construcción;Mortero seco;Masilla de relleno;Silicona neutra|saco 5 kg;saco 25 kg;cartucho 300 ml;bote 1 kg'
    'Madera|Tablero de pino;Listón de haya;Contrachapado de abedul;Moldura de roble;Tablero MDF|60 cm;120 cm;200 cm;244 cm'
    'Decoración|Marco de fotos;Jarrón de cerámica;Vela aromática;Reloj de pared;Lámina enmarcada|estilo nórdico;estilo clásico;estilo rústico;estilo industrial'
    'Ordenación|Caja de almacenaje;Estantería metálica;Perchero de pie;Organizador de cajón;Zapatero de tela|tamaño S;tamaño M;tamaño L;tamaño XL'
    'Puericultura|Biberón anticólicos;Chupete de silicona;Toallitas húmedas;Pañales talla 3;Babero impermeable|0-6 meses;6-12 meses;pack de 2;pack de 4'
    'Cosmética|Crema hidratante;Champú de aloe vera;Gel de baño;Desodorante en spray;Protector solar SPF 50|100 ml;250 ml;400 ml;750 ml'
    'Farmacia|Tiritas surtidas;Gasas estériles;Termómetro digital;Alcohol de 96 grados;Suero fisiológico|caja pequeña;caja grande;formato viaje;pack familiar'
    'Café e infusiones|Café molido natural;Café en grano;Manzanilla en bolsitas;Té verde;Cápsulas de café|250 g;500 g;1 kg;caja de 20'
    'Conservas de pescado|Sardinas en aceite;Mejillones en escabeche;Berberechos al natural;Anchoas del Cantábrico;Calamares en su tinta|lata pequeña;lata mediana;pack de 3;pack de 6'
    'Navidad|Turrón de Jijona;Turrón de Alicante;Polvorones de almendra;Mazapán de Toledo;Peladillas|150 g;300 g;caja surtida;edición regalo'
)
$NumFamilias = $Familias.Count

# Artículos especiales (a mano): familia y posición dentro de la familia (< 10 para que exista con cualquier -Articulos).
$Codigo50 = 'CODIGO-DE-CINCUENTA-CARACTERES-EXACTOS-'.PadRight(50, 'Z')
$Descripcion100 = 'Descripción de cien caracteres exactos para probar el límite del maestro de artículos de DPI: '.PadRight(100, '=')
$Especiales = @(
    @{ Codigo = 'CAÑA01';               Descripcion = 'Caña de pescar 3 m';                Familia = 1;  Posicion = 0 }
    @{ Codigo = 'PIÑA02';               Descripcion = 'Piña natural en rodajas lata 1 kg'; Familia = 13; Posicion = 1 }
    @{ Codigo = 'ÁCIDO03';              Descripcion = 'Ácido cítrico alimentario 500 g';   Familia = 12; Posicion = 2 }
    @{ Codigo = '0042';                 Descripcion = 'Cinta aislante de PVC 19 mm';        Familia = 4;  Posicion = 3 }
    @{ Codigo = '0007';                 Descripcion = 'Llave Allen de 7 mm';                Familia = 7;  Posicion = 4 }
    @{ Codigo = 'REF-ESPECIAL-20CHARS'; Descripcion = 'Cerradura de alta seguridad (código de 20 caracteres)'; Familia = 9; Posicion = 5 }
    @{ Codigo = $Codigo50;              Descripcion = 'Artículo con código de 50 caracteres exactos';          Familia = 18; Posicion = 6 }
    @{ Codigo = 'DESC100';              Descripcion = $Descripcion100;      Familia = 17; Posicion = 7 }
    @{ Codigo = 'CAFÉ09';               Descripcion = 'Café de Colombia molido 250 g';     Familia = 37; Posicion = 8 }
    @{ Codigo = 'MUÑECA10';             Descripcion = 'Muñeca de trapo con vestido de lunares'; Familia = 20; Posicion = 9 }
)
if ($Codigo50.Length -ne 50 -or $Descripcion100.Length -ne 100) { throw 'Longitudes de los especiales mal calculadas.' }

# Reparto de -Articulos entre las familias (las primeras reciben uno más si no es múltiplo de 40).
$Tamanos = New-Object int[] $NumFamilias
for ($f = 0; $f -lt $NumFamilias; $f++) {
    $Tamanos[$f] = [int][math]::Floor($Articulos / $NumFamilias) + $(if ($f -lt ($Articulos % $NumFamilias)) { 1 } else { 0 })
}

$rndMaestro = New-Object System.Random($Semilla)
$Catalogo = New-Object System.Collections.Generic.List[object]   # en el orden del libro
$PorFamilia = New-Object 'System.Collections.Generic.List[object]'
$numeroArt = 0
for ($f = 0; $f -lt $NumFamilias; $f++) {
    $partes = $Familias[$f].Split('|')
    $nombreFamilia = $partes[0]; $bases = $partes[1].Split(';'); $variantes = $partes[2].Split(';')
    $lista = New-Object System.Collections.Generic.List[object]
    for ($s = 0; $s -lt $Tamanos[$f]; $s++) {
        $esp = $null
        foreach ($e in $Especiales) { if ($e.Familia -eq $f -and $e.Posicion -eq $s) { $esp = $e } }
        $peso = $rndMaestro.Next(1, 2501)
        if ($esp) {
            $art = [pscustomobject]@{ Codigo = $esp.Codigo; Descripcion = $esp.Descripcion; Peso = $peso; Familia = $f; NombreFamilia = $nombreFamilia; Especial = $true }
        }
        else {
            $numeroArt++
            $desc = $bases[[int][math]::Floor($s / 4) % 5] + ' ' + $variantes[$s % 4]
            if ($s -ge 20) { $desc += ' v' + ([int][math]::Floor($s / 20) + 1) }
            $art = [pscustomobject]@{ Codigo = 'ART{0:D4}' -f $numeroArt; Descripcion = $desc; Peso = $peso; Familia = $f; NombreFamilia = $nombreFamilia; Especial = $false }
        }
        $Catalogo.Add($art); $lista.Add($art)
    }
    $PorFamilia.Add($lista)
}

function Hoja-Estandar([string]$nombre, $articulos, [scriptblock]$peso = $null) {
    $h = Nueva-Hoja $nombre
    Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
    foreach ($a in $articulos) { Agregar-Fila $h @($a.Codigo, $a.Descripcion, $a.Peso) }
    return $h
}

# ---------------------------------------------------------------------------------------------------------------------
# MAESTROS VÁLIDOS
# ---------------------------------------------------------------------------------------------------------------------
Write-Host 'Generando maestros...'
Escribir-Xlsx 'Maestro_01_valido.xlsx' @(Hoja-Estandar 'Articulos' $Catalogo)
Anotar 'Maestro_01_valido.xlsx' 'Maestro' ("{0} artículos (hoja Articulos; {1} especiales)" -f $Catalogo.Count, $Especiales.Count)

# Maestro_02: 30 pesos decimales y 10 pesos 0 en artículos normales elegidos al azar (deterministas, sin repetir).
$rnd2 = New-Object System.Random($Semilla + 2)
$normales = @(for ($i = 0; $i -lt $Catalogo.Count; $i++) { if (-not $Catalogo[$i].Especial) { $i } })
$elegidos = New-Object System.Collections.Generic.List[int]
while ($elegidos.Count -lt 40) { $x = $normales[$rnd2.Next($normales.Count)]; if (-not $elegidos.Contains($x)) { $elegidos.Add($x) } }
$Decimales = [double[]]@(0.33, 0.5, 2.5, 3.5, 524.6, 0.25, 1.5, 12.4, 99.9, 7.45)
$pesos02 = @{}
for ($k = 0; $k -lt 30; $k++) { $pesos02[$elegidos[$k]] = $Decimales[$k % $Decimales.Count] }
for ($k = 30; $k -lt 40; $k++) { $pesos02[$elegidos[$k]] = 0 }
$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
$redondeados02 = 0; $ceros02 = 0
for ($i = 0; $i -lt $Catalogo.Count; $i++) {
    $a = $Catalogo[$i]
    $p = if ($pesos02.ContainsKey($i)) { $pesos02[$i] } else { $a.Peso }
    Agregar-Fila $h @($a.Codigo, $a.Descripcion, $p)
    $entero = [math]::Round([double]$p, [System.MidpointRounding]::AwayFromZero)
    if ($entero -ne [double]$p) { $redondeados02++ }
    if ($entero -eq 0) { $ceros02++ }
}
Escribir-Xlsx 'Maestro_02_avisos_peso.xlsx' @($h)
Anotar 'Maestro_02_avisos_peso.xlsx' 'Maestro' ("{0} artículos; {1} pesos redondeados; {2} pesos 0" -f $Catalogo.Count, $redondeados02, $ceros02)

# Maestro_03: otro orden, columnas extra y cabeceras con espacios / mayúsculas / tilde.
$h = Nueva-Hoja 'Catálogo 2023'
Agregar-Fila $h @('Peso', 'DESCRIPCIÓN', 'Tipo producto', ' codprod ', 'Circuito', 'Und caja', 'EAN UNIDAD')
$rnd3 = New-Object System.Random($Semilla + 3)
foreach ($a in $Catalogo) {
    $ean = '84' + $rnd3.Next(10000, 99999).ToString($Inv) + $rnd3.Next(100000, 999999).ToString($Inv)
    Agregar-Fila $h @($a.Peso, $a.Descripcion, $a.NombreFamilia, $a.Codigo, @('A', 'B', 'C')[$rnd3.Next(3)], @(6, 12, 24, 48)[$rnd3.Next(4)], $ean)
}
Escribir-Xlsx 'Maestro_03_columnas_extra_y_orden.xlsx' @($h)
Anotar 'Maestro_03_columnas_extra_y_orden.xlsx' 'Maestro' ("{0} artículos (columnas en otro orden y 4 columnas extra)" -f $Catalogo.Count)

# Maestro_04: dos hojas con artículos distintos (la segunda con otro orden de columnas) y una tercera vacía.
$mitad = [int][math]::Floor($Catalogo.Count / 2)
$h1 = Hoja-Estandar 'Almacen Norte' ($Catalogo | Select-Object -First $mitad)
$h2 = Nueva-Hoja 'Almacen Sur'
Agregar-Fila $h2 @('Descripcion', 'Peso', 'CodProd')
foreach ($a in ($Catalogo | Select-Object -Skip $mitad)) { Agregar-Fila $h2 @($a.Descripcion, $a.Peso, $a.Codigo) }
$h3 = Nueva-Hoja 'Notas vacía'
Escribir-Xlsx 'Maestro_04_varias_hojas.xlsx' @($h1, $h2, $h3)
Anotar 'Maestro_04_varias_hojas.xlsx' 'Maestro' ("{0} artículos ({1} + {2} en 2 hojas; 3ª hoja vacía)" -f $Catalogo.Count, $mitad, ($Catalogo.Count - $mitad))

# Maestro_05: 12.000 artículos (los del Maestro_01 + ampliación EXT).
$h = Hoja-Estandar 'Articulos' $Catalogo
$rnd5 = New-Object System.Random($Semilla + 5)
$extra = 12000 - $Catalogo.Count
for ($i = 1; $i -le $extra; $i++) {
    $base = $Catalogo[$rnd5.Next($Catalogo.Count)]
    if ($base.Especial) { $base = $Catalogo[0] }
    Agregar-Fila $h @(('EXT{0:D5}' -f $i), ($base.Descripcion + ' - lote ' + $i), $rnd5.Next(1, 2501))
}
Escribir-Xlsx 'Maestro_05_grande_12000.xlsx' @($h)
Anotar 'Maestro_05_grande_12000.xlsx' 'Maestro' ("12000 artículos ({0} del Maestro_01 + {1} EXT)" -f $Catalogo.Count, $extra)

# Maestro_06: códigos numéricos (celdas numéricas) mezclados con códigos de texto.
$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
$rnd6 = New-Object System.Random($Semilla + 6)
for ($i = 1; $i -le 100; $i++) {
    Agregar-Fila $h @([int](1000 + $i), ('Artículo de código numérico ' + (1000 + $i)), $rnd6.Next(1, 2501))
    Agregar-Fila $h @(('TXT-{0:D3}' -f $i), ('Artículo de código de texto ' + $i), $rnd6.Next(1, 2501))
}
Escribir-Xlsx 'Maestro_06_codigos_numericos.xlsx' @($h)
Anotar 'Maestro_06_codigos_numericos.xlsx' 'Maestro' '200 artículos (100 códigos numéricos 1001-1100 + 100 de texto)'

# ---------------------------------------------------------------------------------------------------------------------
# MAESTROS CON ERROR
# ---------------------------------------------------------------------------------------------------------------------
$h1 = Nueva-Hoja 'Hoja1'
Agregar-Fila $h1 @('CodProd', 'Descripcion', 'Peso')
Agregar-Fila $h1 @('A1', 'Artículo A1', 1)
Agregar-Fila $h1 @('B2', 'Artículo B2', 2)
Agregar-Fila $h1 @('a1', 'Artículo a1 en minúsculas', 3)
Agregar-Fila $h1 @('C3', 'Artículo C3', 4)
Agregar-Fila $h1 @('A1 ', 'Artículo A1 con espacio final', 5)
$h2 = Nueva-Hoja 'Hoja2'
Agregar-Fila $h2 @('CodProd', 'Descripcion', 'Peso')
Agregar-Fila $h2 @(' B2', 'Artículo B2 con espacio inicial (otra hoja)', 6)
Agregar-Fila $h2 @('D4', 'Artículo D4', 7)
Agregar-Fila $h2 @('c3', 'Artículo c3 en minúsculas (otra hoja)', 8)
Escribir-Xlsx 'Maestro_ERR_01_duplicados.xlsx' @($h1, $h2)
Anotar 'Maestro_ERR_01_duplicados.xlsx' 'Maestro ERR' 'A1/a1/"A1 ", B2/" B2" y C3/c3 (entre hojas)'

$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Kilos')
for ($i = 0; $i -lt 5; $i++) { Agregar-Fila $h @($Catalogo[$i].Codigo, $Catalogo[$i].Descripcion, $Catalogo[$i].Peso) }
Escribir-Xlsx 'Maestro_ERR_02_sin_columna_Peso.xlsx' @($h)
Anotar 'Maestro_ERR_02_sin_columna_Peso.xlsx' 'Maestro ERR' 'columna Kilos en lugar de Peso'

$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
Agregar-Fila $h @('P001', 'Tornillo M6 galvanizado caja 100 uds', 3)
Agregar-Fila $h @('P002', 'Tuerca M6 zincada caja 100 uds', 'abc')
Agregar-Fila $h @('P003', 'Arandela plana 6 mm caja 100 uds', '2,5')
Agregar-Fila $h @('P004', 'Tirafondo hexagonal 8 mm caja 100 uds', -3)
Agregar-Fila $h @('P005', 'Tornillo M8 inoxidable caja 100 uds', $null)
Agregar-Fila $h @('P006', 'Llave de paso 1/2 pulgada', 4)
Escribir-Xlsx 'Maestro_ERR_03_pesos_invalidos.xlsx' @($h)
Anotar 'Maestro_ERR_03_pesos_invalidos.xlsx' 'Maestro ERR' 'pesos abc, "2,5" (texto), -3 y vacío'

$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
Agregar-Fila $h @('Q001', 'Martillo de carpintero gama básica', 2)
Agregar-Fila $h @($null, 'Artículo sin código', 5)
Agregar-Fila $h @(''.PadRight(51, 'L'), 'Artículo con código de 51 caracteres', 5)
Agregar-Fila $h @('Q004', $null, 5)
Agregar-Fila $h @('Q005', ''.PadRight(101, 'D'), 5)
Agregar-Fila $h @('Q006', 'Alicate universal gama básica', 1)
Escribir-Xlsx 'Maestro_ERR_04_codigo_y_descripcion.xlsx' @($h)
Anotar 'Maestro_ERR_04_codigo_y_descripcion.xlsx' 'Maestro ERR' 'código vacío y de 51; descripción vacía y de 101'

$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
Escribir-Xlsx 'Maestro_ERR_05_solo_cabecera.xlsx' @($h)
Anotar 'Maestro_ERR_05_solo_cabecera.xlsx' 'Maestro ERR' 'solo la fila de cabecera'

$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso', 'Peso')
for ($i = 0; $i -lt 5; $i++) { Agregar-Fila $h @($Catalogo[$i].Codigo, $Catalogo[$i].Descripcion, $Catalogo[$i].Peso, $Catalogo[$i].Peso) }
Escribir-Xlsx 'Maestro_ERR_06_columna_repetida.xlsx' @($h)
Anotar 'Maestro_ERR_06_columna_repetida.xlsx' 'Maestro ERR' 'dos columnas Peso'

# 13 filas con error (2 a 14), por turnos: peso negativo, código vacío, peso «kg».
$h = Nueva-Hoja 'Articulos'
Agregar-Fila $h @('CodProd', 'Descripcion', 'Peso')
for ($fila = 2; $fila -le 14; $fila++) {
    switch ($fila % 3) {
        2 { Agregar-Fila $h @(('R{0:D3}' -f $fila), ('Artículo de la fila ' + $fila), -1) }
        0 { Agregar-Fila $h @($null, ('Artículo de la fila ' + $fila), 1) }
        1 { Agregar-Fila $h @(('R{0:D3}' -f $fila), ('Artículo de la fila ' + $fila), 'kg') }
    }
}
Escribir-Xlsx 'Maestro_ERR_07_mas_de_10_errores.xlsx' @($h)
Anotar 'Maestro_ERR_07_mas_de_10_errores.xlsx' 'Maestro ERR' '13 filas con error (se muestran 10 "y 3 más")'

[System.IO.File]::WriteAllText((Ruta 'Maestro_ERR_08_no_es_excel.xlsx'),
    "Esto es un fichero de texto con la extensión .xlsx cambiada.`r`nCodProd;Descripcion;Peso`r`nA1;Artículo;1`r`n", $Utf8ConBom)
Anotar 'Maestro_ERR_08_no_es_excel.xlsx' 'Maestro ERR' 'texto con extensión .xlsx'

# =====================================================================================================================
# ROWDATA
# =====================================================================================================================

# Tabla de muestreo: tam entradas con los índices repartidos según los pesos (muestreo O(1) con Random.Next(tam)).
function Tabla-Muestreo([double[]]$pesos, [int]$tam) {
    $total = 0.0; foreach ($p in $pesos) { $total += $p }
    $tabla = New-Object int[] $tam
    $acum = $pesos[0] / $total; $j = 0
    for ($i = 0; $i -lt $tam; $i++) {
        $u = ($i + 0.5) / $tam
        while ($u -gt $acum -and $j -lt $pesos.Count - 1) { $j++; $acum += $pesos[$j] / $total }
        $tabla[$i] = $j
    }
    return , $tabla
}

$Fechas2023 = New-Object string[] 365
for ($d = 0; $d -lt 365; $d++) { $Fechas2023[$d] = ([datetime]'2023-01-01').AddDays($d).ToString('dd/MM/yyyy', $Inv) }

# Familias: popularidad decreciente (Zipf 0,8); artículos de cada familia: Zipf 1,2 (pocos muy vendidos).
$TablaFamilias = Tabla-Muestreo ([double[]]@(for ($f = 0; $f -lt $NumFamilias; $f++) { 1.0 / [math]::Pow($f + 1, 0.8) })) 4000
$TablasPosicion = @(for ($f = 0; $f -lt $NumFamilias; $f++) {
        , (Tabla-Muestreo ([double[]]@(for ($s = 0; $s -lt $Tamanos[$f]; $s++) { 1.0 / [math]::Pow($s + 1, 1.2) })) 1000)
    })
$CodigosFamilia = @(for ($f = 0; $f -lt $NumFamilias; $f++) { , ([string[]]@($PorFamilia[$f] | ForEach-Object { $_.Codigo })) })
# Líneas por pedido (1 a 12, media ~8,2 => ~122.000 pedidos por millón de líneas).
$TablaLineas = Tabla-Muestreo ([double[]]@(3, 3, 4, 5, 6, 7, 9, 10, 12, 13, 14, 14)) 1000
# Cantidades 1-200 sesgadas hacia valores pequeños.
$TablaCantidad = New-Object int[] 1000
for ($i = 0; $i -lt 1000; $i++) { $TablaCantidad[$i] = 1 + [int][math]::Floor(199.999 * [math]::Pow(($i + 0.5) / 1000, 3)) }
$CodigosXXX = @(for ($i = 1; $i -le 200; $i++) { 'XXX{0:D4}' -f $i })
$CodigosEspeciales = @($Especiales | ForEach-Object { $_.Codigo })

# RowData con pedidos por familias. Devuelve líneas, pedidos, líneas con código XXX y apariciones de los especiales.
function Escribir-RowData([string]$nombre, [int]$lineas, [int]$semilla, [int]$porMilXXX, [long]$pedidoInicial) {
    $rnd = New-Object System.Random($semilla)
    $sw = New-Object System.IO.StreamWriter((Ruta $nombre), $false, $Utf8ConBom, 1048576)
    $sb = New-Object System.Text.StringBuilder(2097152)
    $usados = New-Object 'System.Collections.Generic.HashSet[string]'
    $especiales = @{}; foreach ($c in $CodigosEspeciales) { $especiales[$c] = 0 }
    $estimados = [math]::Max(1.0, $lineas / 8.16)
    $restantes = $lineas; $pedidos = 0; $xxx = 0
    try {
        [void]$sb.Append($CabeceraCsv).Append("`r`n")
        while ($restantes -gt 0) {
            $n = $TablaLineas[$rnd.Next(1000)] + 1
            if ($n -gt $restantes) { $n = $restantes }
            $dia = [int][math]::Floor($pedidos * 365 / $estimados); if ($dia -gt 364) { $dia = 364 }
            $prefijo = $Fechas2023[$dia] + ';' + ($pedidoInicial + $pedidos).ToString($Inv) + ';'
            $principal = $TablaFamilias[$rnd.Next(4000)]
            $usados.Clear()
            for ($j = 0; $j -lt $n; $j++) {
                if ($rnd.Next(1000) -lt $porMilXXX) { $codigo = $CodigosXXX[$rnd.Next(200)]; $xxx++ }
                else {
                    $intentos = 0
                    do {
                        $f = if ($rnd.Next(10) -lt 7) { $principal } else { $TablaFamilias[$rnd.Next(4000)] }
                        $codigo = $CodigosFamilia[$f][$TablasPosicion[$f][$rnd.Next(1000)]]
                        $intentos++
                    } while (-not $usados.Add($codigo) -and $intentos -lt 6)
                    if ($especiales.ContainsKey($codigo)) { $especiales[$codigo]++ }
                }
                $cantidad = if ($rnd.Next(100) -eq 0) { - (1 + $rnd.Next(20)) } else { $TablaCantidad[$rnd.Next(1000)] }
                [void]$sb.Append($prefijo).Append($codigo).Append(';').Append($cantidad).Append("`r`n")
            }
            $pedidos++
            $restantes -= $n
            if ($sb.Length -gt 1048576) { $sw.Write($sb.ToString()); [void]$sb.Clear() }
        }
        $sw.Write($sb.ToString())
    }
    finally { $sw.Dispose() }
    return [pscustomobject]@{ Lineas = $lineas; Pedidos = $pedidos; Descartes = $xxx; Especiales = $especiales }
}

Write-Host ("Generando RowData_01 ({0:N0} líneas)..." -f $FilasRowData)
$t = [System.Diagnostics.Stopwatch]::StartNew()
$r01 = Escribir-RowData 'RowData_01_valido_grande.csv' $FilasRowData ($Semilla + 101) 10 23000001
$t.Stop()
$faltan = @($r01.Especiales.Keys | Where-Object { $r01.Especiales[$_] -eq 0 })
Anotar 'RowData_01_valido_grande.csv' 'RowData' ("{0} líneas; {1} pedidos; {2} líneas XXX (descartes); {3:N1} s" -f $r01.Lineas, $r01.Pedidos, $r01.Descartes, $t.Elapsed.TotalSeconds)
if ($faltan.Count -gt 0) { Write-Warning ('RowData_01 no contiene los especiales: ' + ($faltan -join ', ')) }

$r02 = Escribir-RowData 'RowData_02_valido_pequeno.csv' 2000 ($Semilla + 102) 10 24000001
Anotar 'RowData_02_valido_pequeno.csv' 'RowData' ("{0} líneas; {1} pedidos; {2} líneas XXX" -f $r02.Lineas, $r02.Pedidos, $r02.Descartes)
$r03 = Escribir-RowData 'RowData_03_valido_20000.csv' 20000 ($Semilla + 103) 0 25000001
Anotar 'RowData_03_valido_20000.csv' 'RowData' ("{0} líneas; {1} pedidos; {2} líneas XXX" -f $r03.Lineas, $r03.Pedidos, $r03.Descartes)

# Fichero de texto con las líneas dadas (sin final de línea añadido al final: lo decide el llamador).
function Escribir-Texto([string]$nombre, [string]$texto, $codificacion) {
    $sw = New-Object System.IO.StreamWriter((Ruta $nombre), $false, $codificacion)
    try { $sw.Write($texto) } finally { $sw.Dispose() }
}

# Códigos normales (no especiales) del catálogo para los ficheros pequeños.
$Normales = @($Catalogo | Where-Object { -not $_.Especial } | ForEach-Object { $_.Codigo })

# RowData_04: 300 líneas válidas con formatos tolerados, finales LF.
$rnd4 = New-Object System.Random($Semilla + 104)
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append($CabeceraCsv).Append("`n")
$validas04 = 0; $pedidos04 = New-Object 'System.Collections.Generic.HashSet[string]'
for ($i = 0; $i -lt 300; $i++) {
    $fecha = ([datetime]'2023-01-01').AddDays([int][math]::Floor($i * 365 / 300))
    $dd = $fecha.ToString('dd/MM/yyyy', $Inv); $dSin = $fecha.ToString('d/M/yyyy', $Inv)
    $ped = (26000001 + [int][math]::Floor($i / 3)).ToString($Inv)
    $cod = if ($i % 25 -eq 7) { $CodigosEspeciales[[int][math]::Floor($i / 25) % 5] } else { $Normales[$rnd4.Next($Normales.Count)] }
    $cant = 1 + $rnd4.Next(50)
    switch ($i % 10) {
        0 { $linea = "$dd;$ped;$cod;$cant" }
        1 { $linea = "$dd;$ped;$cod;$cant;" }                                   # ';' final
        2 { $linea = "$dd;$ped;`"$cod`";$cant" }                                 # código entre comillas
        3 { $linea = "`"$dd`";`"$ped`";`"$cod`";`"$cant`"" }                     # todo entre comillas
        4 { $linea = "$dSin;$ped;$cod;$cant" }                                   # fecha sin ceros
        5 { $linea = "$dd;$ped;$cod;+$cant" }                                    # cantidad con signo +
        6 { $linea = "  $dd ; $ped ;  $cod  ; $cant " }                         # espacios alrededor
        7 { $linea = "$dd;$ped;$cod;$cant; ;" }                                  # columnas sobrantes vacías
        8 { $linea = "$dd;$ped;$($cod.ToLowerInvariant());$cant" }               # código en minúsculas
        9 { $linea = "$dd;`"$ped;B`";$cod;$cant" }                               # ';' dentro de comillas
    }
    if ($i % 10 -eq 9) { [void]$pedidos04.Add("$ped;B") } else { [void]$pedidos04.Add($ped) }
    [void]$sb.Append($linea).Append("`n"); $validas04++
    if ($i % 20 -eq 19) { [void]$sb.Append("`n") }                              # línea en blanco intercalada
    if ($i -eq 149) { [void]$sb.Append(";;;`n").Append("   `n") }               # solo separadores / solo espacios
}
[void]$sb.Append("`n`n`n")                                                       # líneas en blanco al final
Escribir-Texto 'RowData_04_formatos_toleradas.csv' $sb.ToString() $Utf8ConBom
Anotar 'RowData_04_formatos_toleradas.csv' 'RowData' ("{0} líneas válidas; {1} pedidos; LF, blancos, comillas, espacios, +5, d/m/aaaa" -f $validas04, $pedidos04.Count)

# RowData_05/06/07: el mismo contenido con tildes y Ñ en tres codificaciones.
$rndT = New-Object System.Random($Semilla + 105)
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append($CabeceraCsv).Append("`r`n")
$tildes = @('CAÑA01', 'PIÑA02', 'ÁCIDO03', 'CAFÉ09', 'MUÑECA10')
for ($i = 0; $i -lt 200; $i++) {
    $fecha = $Fechas2023[[int][math]::Floor($i * 365 / 200)]
    $ped = 'AÑO23-{0:D4}' -f (1 + [int][math]::Floor($i / 4))
    $cod = if ($i % 2 -eq 0) { $tildes[[int][math]::Floor($i / 2) % $tildes.Count] } else { $Normales[$rndT.Next($Normales.Count)] }
    [void]$sb.Append("$fecha;$ped;$cod;$(1 + $rndT.Next(30))`r`n")
}
$textoTildes = $sb.ToString()
Escribir-Texto 'RowData_05_ANSI_tildes.csv' $textoTildes $Ansi
Escribir-Texto 'RowData_06_UTF8_tildes.csv' $textoTildes $Utf8SinBom
Escribir-Texto 'RowData_07_UTF16_tildes.csv' $textoTildes $Utf16ConBom
Anotar 'RowData_05_ANSI_tildes.csv' 'RowData' '200 líneas; 50 pedidos; Windows-1252 sin BOM'
Anotar 'RowData_06_UTF8_tildes.csv' 'RowData' '200 líneas; 50 pedidos; UTF-8 sin BOM'
Anotar 'RowData_07_UTF16_tildes.csv' 'RowData' '200 líneas; 50 pedidos; UTF-16 LE con BOM'

# ---------------------------------------------------------------------------------------------------------------------
# ROWDATA CON ERROR (UTF-8 con BOM, CRLF)
# ---------------------------------------------------------------------------------------------------------------------
function Escribir-Lineas([string]$nombre, [string[]]$lineas) {
    Escribir-Texto $nombre (($lineas -join "`r`n") + "`r`n") $Utf8ConBom
}

Escribir-Lineas 'RowData_ERR_01_fechas.csv' @(
    $CabeceraCsv                       # 1
    '02/01/2023;2300001;ART0001;5'     # 2
    '2023-01-01;2300002;ART0002;5'     # 3
    '03/01/2023;2300003;ART0003;5'     # 4
    '01-01-2023;2300004;ART0004;5'     # 5
    '31/02/2023;2300005;ART0005;5'     # 6
    '04/01/2023;2300006;ART0006;5'     # 7
    '01/13/2023;2300007;ART0007;5'     # 8
    ';2300008;ART0008;5'               # 9  fecha vacía
    '01/01/2023 10:30;2300009;ART0009;5' # 10
    '05/01/2023;2300010;ART0010;5'     # 11
)
Anotar 'RowData_ERR_01_fechas.csv' 'RowData ERR' '6 fechas inválidas (líneas 3, 5, 6, 8, 9, 10)'

Escribir-Lineas 'RowData_ERR_02_cantidades.csv' @(
    $CabeceraCsv
    '02/02/2023;2300101;ART0001;5'     # 2
    '02/02/2023;2300101;ART0002;1,5'   # 3
    '02/02/2023;2300102;ART0003;1.5'   # 4
    '02/02/2023;2300102;ART0004;abc'   # 5
    '02/02/2023;2300103;ART0005;'      # 6  vacía
    '02/02/2023;2300103;ART0006;2147483648' # 7
    '02/02/2023;2300104;ART0007;3'     # 8
)
Anotar 'RowData_ERR_02_cantidades.csv' 'RowData ERR' '5 cantidades inválidas (líneas 3 a 7)'

Escribir-Lineas 'RowData_ERR_03_columnas.csv' @(
    $CabeceraCsv
    '01/03/2023;2300201;ART0001;5'         # 2
    '01/03/2023;2300202;ART0002'           # 3  3 columnas
    '01/03/2023;2300203;ART0003;5'         # 4
    '01/03/2023;2300204;ART0004;5;extra'   # 5  5 columnas con contenido
    '01/03/2023,2300205,ART0005,5'         # 6  separador coma: 1 columna
)
Anotar 'RowData_ERR_03_columnas.csv' 'RowData ERR' '3, 5 y 1 columnas (líneas 3, 5, 6)'

Escribir-Lineas 'RowData_ERR_04_vacios_y_largos.csv' @(
    $CabeceraCsv
    '01/04/2023;2300301;ART0001;5'               # 2
    '01/04/2023;;ART0002;5'                      # 3  pedido vacío
    '01/04/2023;2300303;;5'                      # 4  código vacío
    ('01/04/2023;' + ''.PadRight(51, '9') + ';ART0004;5')   # 5  pedido de 51
    ('01/04/2023;2300305;' + ''.PadRight(51, 'Z') + ';5')   # 6  código de 51
    '01/04/2023;2300306;ART0006;5'               # 7
)
Anotar 'RowData_ERR_04_vacios_y_largos.csv' 'RowData ERR' 'pedido/código vacíos y de 51 caracteres (líneas 3 a 6)'

[System.IO.File]::WriteAllBytes((Ruta 'RowData_ERR_05_vacio.csv'), [byte[]]@())
Anotar 'RowData_ERR_05_vacio.csv' 'RowData ERR' '0 bytes'

Escribir-Lineas 'RowData_ERR_06_solo_cabecera.csv' @($CabeceraCsv)
Anotar 'RowData_ERR_06_solo_cabecera.csv' 'RowData ERR' 'solo la cabecera'

# 20.000 líneas de datos (líneas 2 a 20001) con un único error en la línea física 15.000.
$rndE = New-Object System.Random($Semilla + 107)
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append($CabeceraCsv).Append("`r`n")
for ($linea = 2; $linea -le 20001; $linea++) {
    $fecha = if ($linea -eq 15000) { '31/04/2023' } else { $Fechas2023[[int][math]::Floor(($linea - 2) * 365 / 20000)] }
    $ped = (27000001 + [int][math]::Floor(($linea - 2) / 8)).ToString($Inv)
    [void]$sb.Append($fecha).Append(';').Append($ped).Append(';').Append($Normales[$rndE.Next($Normales.Count)]).Append(';').Append(1 + $rndE.Next(100)).Append("`r`n")
}
Escribir-Texto 'RowData_ERR_07_error_tardio_20000.csv' $sb.ToString() $Utf8ConBom
Anotar 'RowData_ERR_07_error_tardio_20000.csv' 'RowData ERR' '20000 líneas; fecha 31/04/2023 en la línea 15000'

# 30 líneas de datos (2 a 31); las impares tienen error (15): cantidad «x» o fecha «2023/01/01».
$lineas08 = New-Object System.Collections.Generic.List[string]
$lineas08.Add($CabeceraCsv)
for ($linea = 2; $linea -le 31; $linea++) {
    $ped = (2300400 + $linea).ToString($Inv)
    if ($linea % 2 -eq 0) { $lineas08.Add("10/05/2023;$ped;ART0001;2") }
    elseif ($linea % 4 -eq 3) { $lineas08.Add("10/05/2023;$ped;ART0002;x") }
    else { $lineas08.Add("2023/01/01;$ped;ART0003;2") }
}
Escribir-Lineas 'RowData_ERR_08_mas_de_10_errores.csv' $lineas08.ToArray()
Anotar 'RowData_ERR_08_mas_de_10_errores.csv' 'RowData ERR' '15 errores (se muestran 10 "y 5 más")'

Escribir-Lineas 'RowData_ERR_09_linea_demasiado_larga.csv' @(
    $CabeceraCsv
    '01/06/2023;2300501;ART0001;5'
    ('01/06/2023;2300502;' + ''.PadRight(70000, 'A') + ';5')   # línea 3: 70.021 caracteres
    '01/06/2023;2300503;ART0003;5'
)
Anotar 'RowData_ERR_09_linea_demasiado_larga.csv' 'RowData ERR' 'línea 3 de 70.021 caracteres'

Escribir-Lineas 'RowData_ERR_10_comilla_sin_cerrar.csv' @(
    $CabeceraCsv
    '01/07/2023;2300601;ART0001;5'
    '01/07/2023;2300602;"ART0002";5'
    '01/07/2023;"2300603;ART0003;5'      # línea 4: la comilla no se cierra
    '01/07/2023;2300604;ART0004;5'
)
Anotar 'RowData_ERR_10_comilla_sin_cerrar.csv' 'RowData ERR' 'comilla sin cerrar en la línea 4'

# =====================================================================================================================
# RESUMEN
# =====================================================================================================================
$reloj.Stop()
Write-Host ''
Write-Host ('Ficheros generados en ' + $Salida)
$Resumen | Format-Table -AutoSize @{ n = 'Fichero'; e = { $_.Fichero } }, @{ n = 'Bytes'; e = { '{0:N0}' -f $_.Bytes }; a = 'right' }, @{ n = 'Contenido'; e = { $_.Contenido } } | Out-String -Width 220 | Write-Host
Write-Host ('RowData_01: {0:N0} líneas, {1:N0} pedidos, {2:N0} líneas con código XXX (descartes esperados al Actualizar con Maestro_01).' -f $r01.Lineas, $r01.Pedidos, $r01.Descartes)
Write-Host ('RowData_01, apariciones de los especiales: ' + (($CodigosEspeciales | ForEach-Object { '{0}={1}' -f $_, $r01.Especiales[$_] }) -join ', '))
Write-Host ('RowData_02: {0} pedidos, {1} XXX. RowData_03: {2} pedidos.' -f $r02.Pedidos, $r02.Descartes, $r03.Pedidos)
Write-Host ('Maestro_02: {0} pesos redondeados, {1} pesos 0.' -f $redondeados02, $ceros02)
Write-Host ('Tiempo total: {0:N1} s' -f $reloj.Elapsed.TotalSeconds)
