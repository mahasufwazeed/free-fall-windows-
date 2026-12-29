"""Sign, install and launch Raptra on a paired iPhone. Use the user's Xcode account only."""
import json
import plistlib
import argparse
from datetime import datetime, timezone
import re
import subprocess as sp
from pathlib import Path
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
PROJECT = ROOT / 'Raptra.xcodeproj'
if not PROJECT.is_dir():
    PROJECT = ROOT.parents[1] / 'iphone' / 'Raptra.xcodeproj'
BUNDLE = 'in.mahasuf.raptra.native'

def output(*args):
    return sp.check_output(args, text=True, cwd=ROOT)

def phones():
    devices = json.loads(output('xcrun', 'xcdevice', 'list', '--timeout', '8'))
    return [d for d in devices if not d.get('simulator', True) and d.get('available') and
            d.get('platform') == 'com.apple.platform.iphoneos' and
            d.get('modelCode', '').startswith('iPhone') and d.get('identifier')]

def signing_teams():
    # Only look at public certificates with a matching usable signing identity.
    names = output('security', 'find-identity', '-v', '-p', 'codesigning')
    if 'Apple Development:' not in names:
        return []
    pem = output('security', 'find-certificate', '-a', '-c', 'Apple Development:', '-p')
    teams = set()
    for cert in re.findall(r'-----BEGIN CERTIFICATE-----.*?-----END CERTIFICATE-----', pem, re.S):
        info = sp.check_output(['openssl', 'x509', '-noout', '-fingerprint', '-sha1', '-subject', '-nameopt', 'RFC2253'],
                               input=cert+'\n', text=True)
        fingerprint = re.search(r'(?i)fingerprint=([0-9a-f:]+)', info)
        team = re.search(r'\bOU=([A-Z0-9]{10})\b', info)
        if team and fingerprint and fingerprint.group(1).replace(':', '').upper() in names.upper():
            teams.add(team.group(1))
    return sorted(teams)

def select(label, items, display):
    if len(items) == 1:
        return items[0]
    for index, item in enumerate(items):
        print(index+1, display(item))
    value = input('Choose '+label+' number or press Return to cancel: ').strip()
    if not value.isdigit() or not 1 <= int(value) <= len(items):
        raise SystemExit('No selection. Nothing installed.')
    return items[int(value)-1]

def verify(app, device, team):
    sp.run(['codesign', '--verify', '--strict', str(app)], check=True)
    info = plistlib.loads((app / 'Info.plist').read_bytes())
    if info['CFBundleIdentifier'] != BUNDLE:
        raise SystemExit('Unexpected bundle identifier. Installation stopped.')
    profile = plistlib.loads(sp.check_output(['security', 'cms', '-D', '-i', str(app / 'embedded.mobileprovision')]))
    if team not in profile['TeamIdentifier'] or device not in profile.get('ProvisionedDevices', []):
        raise SystemExit('The signed profile does not cover this team and phone.')
    expiry = profile['ExpirationDate'].replace(tzinfo=timezone.utc)
    if expiry <= datetime.now(timezone.utc):
        raise SystemExit('The profile has expired.')
    print('Profile valid until', expiry.astimezone().isoformat(timespec='minutes'))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Check prerequisites without installing')
    parser.add_argument('--export', action='store_true', help='Also request a development IPA from Xcode')
    args = parser.parse_args()
    if not PROJECT.is_dir():
        raise SystemExit('Raptra.xcodeproj was not found.')
    devices = phones()
    teams = signing_teams()
    print('Available physical iPhones:', len(devices), 'Signing teams:', len(teams))
    if not teams:
        raise SystemExit('Sign in to Xcode and create an Apple Development certificate.')
    if not devices:
        raise SystemExit('Connect and unlock your iPhone, trust this Mac and enable Developer Mode.')
    phone = select('iPhone', devices, lambda item: item.get('name', 'iPhone'))
    team = select('Apple signing team', teams, str)
    device = phone['identifier']
    if args.check:
        return
    destination = Path.home() / 'Library' / 'Developer' / 'Raptra' / datetime.now().strftime('%Y%m%d-%H%M%S')
    destination.mkdir(parents=True, exist_ok=False)
    archive = destination / 'Raptra.xcarchive'
    with TemporaryDirectory(prefix='Raptra-build-') as build:
        sp.run(['xcodebuild', '-quiet', '-project', str(PROJECT), '-scheme', 'Raptra',
                '-configuration', 'Release', '-destination', 'platform=iOS,id='+device,
                '-derivedDataPath', build, '-archivePath', str(archive),
                '-allowProvisioningUpdates', '-allowProvisioningDeviceRegistration',
                'DEVELOPMENT_TEAM='+team, 'CODE_SIGN_STYLE=Automatic', 'archive'], check=True)
        app = archive / 'Products/Applications/Raptra.app'
        verify(app, device, team)
        sp.run(['xcrun', 'devicectl', 'device', 'install', 'app', '--device', device, str(app)], check=True)
        sp.run(['xcrun', 'devicectl', 'device', 'process', 'launch', '--terminate-existing',
                '--device', device, BUNDLE], check=True)
        print('Installed and launched Raptra. Re-run this installer to renew. Archive:', archive)
        if args.export:
            options = Path(build) / 'ExportOptions.plist'
            options.write_bytes(plistlib.dumps(dict(method='debugging', signingStyle='automatic', teamID=team)))
            export = destination / 'Export'
            result = sp.run(['xcodebuild', '-exportArchive', '-archivePath', str(archive),
                             '-exportPath', str(export), '-exportOptionsPlist', str(options),
                             '-allowProvisioningUpdates'])
            if result.returncode or not list(export.glob('*.ipa')):
                raise SystemExit('Direct installation succeeded. Xcode did not export an IPA.')
            print('Development IPA exported to', export)

if __name__ == '__main__':
    try:
        main()
    except (sp.CalledProcessError, OSError, ValueError, KeyError, plistlib.InvalidFileException) as error:
        raise SystemExit('Raptra installer failed. Check the Xcode diagnostics above. ' + type(error).__name__)
