#!/usr/bin/perl
# Busca los textos del juego que faltan en Assets/_Project/Resources/Idiomas.txt y los que ya no usa nadie.
# Se ejecuta desde la carpeta del proyecto: perl Tools/Idiomas/comprobar.pl
use strict; use warnings; use utf8; use open qw(:std :encoding(UTF-8)); use File::Find;

my (%used, %rows, $bad);
sub slurp { open my $f, '<', $_[0] or die "$_[0]: $!"; local $/; my $t = <$f>; $t =~ s/\r//g; return $t; }

# Parte los argumentos de una llamada, respetando textos, {datos} y paréntesis.
sub literal {
    my ($s, $i) = @_; # $i apunta a la comilla o al $ que la abre.
    my $dollar = substr($s, $i, 1) eq '$'; $i++ if $dollar; $i++;
    my ($out, $n) = ('', 0);
    while ($i < length $s) {
        my $c = substr($s, $i, 1);
        if ($c eq '\\') { $out .= substr($s, $i + 1, 1); $i += 2; next; }
        return ($out, $i + 1) if $c eq '"';
        if ($dollar && $c eq '{') {
            my $depth = 1; $i++;
            while ($depth) {
                my $d = substr($s, $i, 1);
                if ($d eq '"') { (undef, $i) = literal($s, $i); next; }
                $depth++ if $d eq '{'; $depth-- if $d eq '}'; $i++;
            }
            $out .= '{' . $n++ . '}'; next;
        }
        $out .= $c; $i++;
    }
    die "texto sin cerrar\n";
}

find({ no_chdir => 1, wanted => sub {
    return unless /\.cs$/ && !/DevCapture|Loc\.cs|GraphicsOptions/;
    my $s = slurp($_);
    while ($s =~ /Loc\.[TF]\(\s*(?=\$?")/g) {
        my (undef, $i) = literal($s, pos $s);
        next unless substr($s, $i) =~ /^(\s*,\s*)\$?"/;
        my ($english) = literal($s, $i + length $1);
        $used{$english} //= $_;
    }
    while ($s =~ /Loc\.T\(_\w+\.Name, "([^"]*)"\)|English = "([^"]*)"|\bName\("\w+", "[^"]*", "([^"]*)"\)/g) { $used{$1 // $2 // $3} //= $_; }
    while (/GameFlow\.cs$/ && $s =~ /^\s*\("[^"]*", "([^"]*)"\),|new GameMap\([^,]*, "[^"]*", "([^"]*)", "[^"]*", "([^"]*)"\)/mg) { $used{$_} //= 'GameFlow.cs' for grep { defined } $1, $2, $3; }
} }, 'Assets/_Project/Scripts/Gameplay');

my $options = slurp('Assets/_Project/Scripts/Gameplay/GraphicsOptions.cs');
while ($options =~ /new Level\("[^"]*", "([^"]*)"|new Entry\("[^"]*", "([^"]*)",\s*"[^"]*",\s*"([^"]*)"/g) { $used{$_} //= 'GraphicsOptions.cs' for grep { defined  && /[A-Za-z]{2}| m$/ } $1, $2, $3; }

for my $asset (glob 'Assets/_Project/ScriptableObjects/UpgradesLab/*.asset') {
    my $s = slurp($asset);
    while ($s =~ /^  (?:displayName|description|flavor)En: (.*(?:\n    .*)*)/mg) {
        my $t = $1; $t =~ s/\n\s+/ /g; $t =~ s/^"(.*)"$/$1/ and $t =~ s/\\"/"/g; $t =~ s/^'(.*)'$/$1/ and $t =~ s/''/'/g;
        $used{$t} //= $asset if length $t;
    }
}

for (split /\n/, slurp('Assets/_Project/Resources/Idiomas.txt')) {
    next if /^#/ || !length;
    my @cells = split /\|/, $_, -1;
    if (@cells != 9) { print "COLUMNAS (" . @cells . "): $_\n"; $bad++; next; }
    print "REPETIDO: $cells[0]\n" and $bad++ if $rows{$cells[0]}++;
    my $want = join ',', sort $cells[0] =~ /\{\d+\}/g;
    for my $c (1 .. 8) {
        print "VACÍO ($c): $cells[0]\n" and $bad++ unless length $cells[$c];
        print "DATOS ($c): $cells[0]\n" and $bad++ if $want ne join ',', sort $cells[$c] =~ /\{\d+\}/g;
    }
}
for (sort keys %used) { next if $rows{$_} || $_ eq '?'; print "FALTA: «$_»  ($used{$_})\n"; $bad++; }
for (sort keys %rows) { print "SOBRA: «$_»\n" unless $used{$_}; }
print scalar(keys %used) . " textos en el juego, " . scalar(keys %rows) . " en la tabla, " . ($bad // 0) . " problemas.\n";
exit($bad ? 1 : 0);
