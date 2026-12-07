# セキュリティポリシー

QBDrumMap のセキュリティ上の問題を見つけた場合の報告方法です。

*English summary: please report suspected vulnerabilities privately through GitHub's "Report a vulnerability" button on this repository's Security > Advisories page. Please do not open a public issue for a suspected vulnerability.*

## サポート対象のバージョン

セキュリティ修正の対象は、最新の公開版のみです。古い版（WPF版の2.x以前を含む）への修正の提供は保証しません。

## 脆弱性の報告方法

脆弱性の疑いがある場合は、公開の Issue や Pull Request に書かず、GitHub の非公開の脆弱性報告を使ってください。

1. このリポジトリの **Security** タブを開きます。
2. **Advisories** を開き、**Report a vulnerability** を選びます。
3. 次の内容を、分かる範囲で書いてください。
   - 影響を受ける版と、確認した環境（Windows、.NET の版）
   - 再現手順、または問題を示す最小のファイル（個人情報を含めないでください）
   - 想定される影響

非公開の報告画面が表示されない場合は、機密情報を含まない範囲で Issue を作成し、「脆弱性の報告方法について連絡したい」とだけ書いてください。詳細は、連絡の手段を決めてからやり取りします。

## 対応の目安

個人が保守しているため、返信の時期や修正の時期は保証できません。確認でき次第、報告者と非公開で調整し、修正後に必要な範囲で公開します。

## 対象範囲

- 対象：このリポジトリのコードと、このリポジトリの Releases で配布する QBDrumMap。
- 対象外：第三者の依存パッケージ（Avalonia など）自体の脆弱性。第三者の依存の問題は、各プロジェクトへ報告してください。
