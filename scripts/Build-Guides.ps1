# Writes an HTML page beside each public Markdown document in docs/. GitHub Pages serves
# the folder as it is, so the pages are committed together with their Markdown.
param([string]$Repository = (Split-Path $PSScriptRoot))
$ErrorActionPreference = 'Stop'

$site = 'https://benjibutten.github.io/MicMixer/'
$blob = 'https://github.com/benjibutten/MicMixer/blob/main/'

# Each public document, with the description search engines show for it.
$documents = [ordered]@{
    'guides/fivem-music-through-mic' = 'Play music through your mic in FiveM without holding push-to-talk. Set up a virtual cable, bind the talk key and keep the music going while your voice waits for a hotkey.'
    'guides/discord-single-input'    = 'Send your microphone and your music to Discord as one input. Which devices to pick, and which Discord settings to turn off so the music comes through.'
    'manual'                         = 'Every MicMixer setting: hotkeys, push-to-talk, music sources and routing, monitoring, the overlay, local data and troubleshooting.'
    'stream-overlay'                 = 'Show the MicMixer mic and music status in OBS Studio or Streamlabs Desktop with a browser source.'
    'control-api'                    = 'Control the MicMixer music player from another Windows app over a local named pipe.'
}

foreach ($document in $documents.GetEnumerator()) {
    $markdown = Join-Path $Repository "docs/$($document.Key).md"
    $root = '../' * ($document.Key.Split('/').Count - 1)
    $address = "$site$($document.Key).html"

    $body = (ConvertFrom-Markdown -Path $markdown).Html
    # A link that leaves docs/ points at a repository file, which the site does not serve.
    $body = $body -replace "href=`"$([regex]::Escape("$root../"))", "href=`"$blob"
    $body = $body -replace '(href="(?!https?:)[^"#]*)\.md(?=["#])', '$1.html'
    $body = $body -replace '<table>', '<div class="table-scroll"><table>' -replace '</table>', '</table></div>'

    if ($body -notmatch '<h1[^>]*>(.+?)</h1>') { throw "$markdown has no title." }
    $title = $Matches[1]

    $page = @"
<!DOCTYPE html>
<!-- Written by scripts/Build-Guides.ps1 from the Markdown file with the same name. Edit that file. -->
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>$title | MicMixer</title>
<meta name="description" content="$($document.Value)">
<meta property="og:type" content="article">
<meta property="og:url" content="$address">
<meta property="og:title" content="$title">
<meta property="og:description" content="$($document.Value)">
<meta property="og:image" content="${site}assets/micmixer-main.png">
<link rel="canonical" href="$address">
<link rel="icon" href="${root}assets/icon.png">
<link rel="stylesheet" href="${root}assets/guide.css">
</head>
<body>

<header class="top">
  <div class="wrap top-inner">
    <img src="${root}assets/icon.png" alt="" width="64" height="64">
    <a class="name" href="${root}index.html">MicMixer</a>
    <nav class="top-links">
      <a href="${root}index.html#use">What it's for</a>
      <a href="${root}index.html#setup">Setup</a>
      <a href="${root}index.html#guides">Guides</a>
      <a href="https://github.com/benjibutten/MicMixer">GitHub</a>
    </nav>
  </div>
</header>

<main class="wrap">
  <p class="crumb"><a href="${root}index.html#guides">← MicMixer</a> / <span>$title</span></p>
  <article class="doc">
$body
  </article>
</main>

<footer>
  <div class="wrap">
    <p>
      <a href="${root}index.html">MicMixer</a> ·
      <a href="https://github.com/benjibutten/MicMixer">Source on GitHub</a> ·
      <a href="${root}privacy.html">Privacy policy</a>
    </p>
  </div>
</footer>

</body>
</html>
"@
    $output = [IO.Path]::ChangeExtension($markdown, '.html')
    [IO.File]::WriteAllText($output, $page.ReplaceLineEndings("`n") + "`n")
    Write-Output "docs/$($document.Key).html"
}
