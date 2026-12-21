name: Bug report
description: Report a bug or unexpected behaviour in agPod
title: "[Bug]: "
labels: ["bug"]
body:
  - type: textarea
    id: what-happened
    attributes:
      label: What happened?
      description: A short, clear description of the bug and what you expected instead.
    validations:
      required: true
  - type: textarea
    id: steps
    attributes:
      label: Steps to reproduce
      placeholder: |
        1. Open...
        2. Click...
        3. See...
  - type: input
    id: version
    attributes:
      label: agPod version
      placeholder: e.g. 0.9.1
    validations:
      required: true
  - type: dropdown
    id: arch
    attributes:
      label: PC architecture
      options:
        - x64 (Intel / AMD)
        - ARM64 (Snapdragon / Windows on ARM)
    validations:
      required: true
  - type: input
    id: windows
    attributes:
      label: Windows version / build
      placeholder: e.g. Windows 11 24H2 (Build 26100)
  - type: textarea
    id: logs
    attributes:
      label: Crash logs (if applicable)
      description: Check Settings → About & updates → Error logs (or %APPDATA%\agPod\crash-*.log). Please remove any personal info before pasting.
