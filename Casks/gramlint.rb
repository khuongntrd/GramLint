cask "gramlint" do
  version "0.1.0"
  sha256 :no_check

  url "https://github.com/khuongntrd/GramLint/releases/download/v#{version}/GramLint-v#{version}-macos-arm64.zip"
  name "GramLint"
  desc "Menu bar grammar fixer that rewrites selected text with on-device AI"
  homepage "https://github.com/khuongntrd/GramLint"

  depends_on arch: :arm64
  depends_on macos: :monterey

  app "GramLint.app"

  # The app is ad-hoc signed, not notarized: clear the quarantine flag so Gatekeeper lets it open.
  postflight_steps do
    run "/usr/bin/xattr", args: ["-dr", "com.apple.quarantine", "{{appdir}}/GramLint.app"]
  end

  uninstall quit: "app.gramlint.desktop"

  zap trash: "~/Library/Application Support/GramLint"
end
