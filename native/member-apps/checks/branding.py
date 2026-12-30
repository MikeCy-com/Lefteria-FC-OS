"""Portable checks for the native target artwork and launcher metadata."""
import json
import plistlib
import struct
import xml.etree.ElementTree as ET
from pathlib import Path

android = Path('android/src')
attr = '{http://schemas.android.com/apk/res/android}'
club = ET.parse(android / 'clubOS/AndroidManifest.xml').find('application')
school = ET.parse(android / 'playerx/AndroidManifest.xml').find('application')
assert club.get(attr + 'icon') == '@drawable/crest'
assert club.get(attr + 'theme') == '@android:style/Theme.Material.NoActionBar'
assert school.get(attr + 'icon') == '@mipmap/playerx_launcher'
assert school.get(attr + 'theme') == '@style/PlayerXTheme'
resources = android / 'playerx/res'
launcher = ET.parse(resources / 'mipmap-anydpi-v26/playerx_launcher.xml')
assert launcher.find('background').get(attr + 'drawable') == '@android:color/black'
foreground = launcher.find('foreground/inset')
assert foreground.get(attr + 'drawable') == '@drawable/playerx_icon'
assert foreground.get(attr + 'inset') == '21%'
gradle = Path('android/build.gradle').read_text()
assert "sourceSets.playerx.res.srcDir(layout.buildDirectory.dir('generated/playerx/res'))" in gradle
assert "sourceSets.main.res.srcDir(layout.buildDirectory.dir('generated/playerx/res'))" not in gradle
for name in ['icon', 'wordmark']:
    source = Path('../../frontend/static/playerx') / (name + '.webp')
    data = source.read_bytes()
    assert data[:4] == b'RIFF' and data[8:12] == b'WEBP' and str(source) in gradle

ios = Path('ios')
catalog = ios / 'PlayerX.xcassets'
project = (ios / 'project.yml').read_text()
club_target, school_target = project.split('\nschemes:')[0].split('\n  PlayerX:')
for name in (catalog.name, 'PlayerX-Info.plist', 'ASSETCATALOG_COMPILER_APPICON_NAME: AppIcon'):
    assert name in school_target and name not in club_target
# The OS owns one approved FootVers emblem. Keep it out of both PlayerX targets.
icon_path = 'club-assets/drawable-nodpi/footvers.png'
icon_bytes = Path(icon_path).read_bytes()
assert icon_bytes[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', icon_bytes[16:24]) == (192,192)
assert '../' + icon_path in club_target and icon_path not in school_target
assert "sourceSets.clubOS.res.srcDir('../club-assets')" in gradle
assert all('sourceSets.clubOS.' in line for line in gradle.splitlines() if 'club-assets' in line)
club_info = plistlib.loads((ios / 'Info.plist').read_bytes())
school_info = plistlib.loads((ios / 'PlayerX-Info.plist').read_bytes())
# The common source folders build into two apps. The V4 art and fonts belong only to ClubOS.
fonts = ['club_body.ttf', 'club_bold.ttf', 'club_display.ttf']
assert club_info.pop('UIAppFonts') == fonts and 'UIAppFonts' not in school_info
resources = [Path('club-assets/font') / name for name in fonts]
resources += [Path('club-assets/drawable-nodpi/club_' + name + '.jpg')
              for name in ('home_coach','home_family','home_management','home_player','kit')]
resources.append(Path('club-assets/raw/club_font_license.txt'))
for asset in resources:
    assert '../' + str(asset) in club_target and str(asset) not in school_target
    data = asset.read_bytes()
    if asset.suffix == '.jpg':
        assert data[:2] == bytes((255,216)) and data[-2:] == bytes((255,217)) and len(data) < 225_000
    elif asset.suffix == '.ttf':
        assert data[:4] == bytes((0,1,0,0))
    else:
        assert b'SIL OPEN FONT LICENSE' in data
launch = school_info.pop('UILaunchScreen')
# Only the club application has a FootVers button or an OS update target.
for key, setting in [('FootVersHost', 'OS_COMPANION_HOST'), ('FootVersAppStoreID', 'OS_COMPANION_STORE'),
                     ('FootVersPublished', 'FOOTVERS_APP_STORE_PUBLISHED'), ('ClubOSAppStoreID', 'OS_UPDATE_STORE')]:
    assert club_info.pop(key) == '$(' + setting + ')' and key not in school_info
    assert setting in club_target and setting not in school_target
assert not club_info.pop('UILaunchScreen') and club_info == school_info
assert launch['UIImageName'] == 'PlayerXWordmark' and launch['UIColorName'] == 'PlayerXBlack'
assert launch['UIImageRespectsSafeAreaInsets']
black = json.loads((catalog / 'PlayerXBlack.colorset/Contents.json').read_text())
components = black['colors'][0]['color']['components']
assert all(float(components[c]) == 0 for c in ('red', 'green', 'blue'))
assert float(components['alpha']) == 1

def opaque_png(path, width, height):
    data = path.read_bytes()
    assert data[:8] == b'\x89PNG\r\n\x1a\n' and data[12:16] == b'IHDR'
    assert struct.unpack('>IIBB', data[16:26]) == (width, height, 8, 2)
    assert b'tRNS' not in data and data[-8:-4] == b'IEND'

icons = catalog / 'AppIcon.appiconset'
icon, = json.loads((icons / 'Contents.json').read_text())['images']
assert icon['size'] == '1024x1024' and icon['platform'] == 'ios' and icon['idiom'] == 'universal'
opaque_png(icons / icon['filename'], 1024, 1024)
marks = catalog / 'PlayerXWordmark.imageset'
images = json.loads((marks / 'Contents.json').read_text())['images']
assert {entry['scale'] for entry in images} == {'2x', '3x'}
for entry in images:
    scale = int(entry['scale'][0])
    opaque_png(marks / entry['filename'], 216 * scale, 144 * scale)
print('PlayerX-only launchers, wordmarks, launch screen and club branding passed')
