"""Validate M0 documentation structure and local Markdown links; no ERP code is built."""
from pathlib import Path
import os
import re
import sys
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[1]
REQUIRED = [
    'README.md', 'AGENTS.md', 'LICENSE', 'SECURITY.md', 'CONTRIBUTING.md',
    'docs/PRODUCT_REQUIREMENTS.md', 'docs/ARCHITECTURE.md',
    'docs/DOMAIN_MODEL.md', 'docs/ROADMAP.md', 'docs/TEST_STRATEGY.md',
    'docs/DEMO_SCENARIO.md', 'docs/CODEX_M1_PROMPT.md', 'docs/GITHUB_SETUP.md',
    'docs/decisions/0001-modular-monolith.md',
    'docs/decisions/0002-ledger-first-inventory.md',
    'docs/decisions/0003-bom-versioning.md',
    'samples/woodworking_demo.json',
]

issues = []
for rel in REQUIRED:
    if not (ROOT / rel).is_file():
        issues.append(f'Missing required file: {rel}')

link_pattern = re.compile(r'(?<!!)\[[^\]]+\]\(([^)]+)\)')
IGNORED_DIRS = {'.git', '.nuget', '.dotnet', 'node_modules', 'bin', 'obj', 'dist', 'coverage', 'TestResults', '__pycache__'}
for current, dirs, files in os.walk(ROOT):
    dirs[:] = [name for name in dirs if name not in IGNORED_DIRS]
    for filename in files:
        if not filename.endswith('.md'):
            continue
        md = Path(current) / filename
        for target in link_pattern.findall(md.read_text(encoding='utf-8')):
            link = target.split('#', 1)[0].split('?', 1)[0].strip()
            if not link or link.startswith(('https://', 'http://', 'mailto:')):
                continue
            path = (md.parent / unquote(link)).resolve()
            if not path.is_relative_to(ROOT.resolve()) or not path.exists():
                issues.append(f'Invalid local link: {md.relative_to(ROOT)} -> {link}')

if issues:
    print('M0 validation FAILED:')
    for issue in issues:
        print('-', issue)
    sys.exit(1)
print(f'M0 validation passed: {len(REQUIRED)} required files, local Markdown links checked.')
