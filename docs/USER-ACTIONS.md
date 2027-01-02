# 利用者の操作と期待する動き

利用者が ppapd に対してできる操作を、操作の結果が変わる条件ごとに Given / When / Then で並べる。Then には利用者が期待する動きを書く。要件そのものは [要件定義書](PRD.md) にあり、この表は、その要件と利用者の期待がテストで確かめられているか、今の実装が期待と合っているかを示す。

`src/` にあるのはデーモンだけで、ブラウザ拡張はまだない。ブラウザ拡張の中で起きる操作は「ブラウザ拡張の操作」の節にまとめ、今の動きを「未実装」とする。それより前の節の When は、利用者の操作と、その結果デーモンに届くメッセージ（要件定義書の §7）で書く。

リリースはまだないので、古い版の設定ファイルやデータベースを引き継ぐ状態は、この表にない。ブラウザ拡張が形式の誤ったメッセージを送る場合は、利用者の操作に当たらないので、この表にない。

## 表の読み方

| 列 | 書くこと |
| --- | --- |
| 出どころ | Then を定めている要件定義書の番号。要件定義書に定めがなく、利用者の立場から推測した期待は「推測」と書く |
| テスト | その動きを確かめているテストの名前。`※` を付けたテストは、まだ `draft` ブランチに入っていない。テストがなければ「なし」と書く |
| 今の動き | 「合う」「違う」「未実装」「未確認」のどれか。「違う」と「合う」のうち、テストではなくコードを読んで判断しただけのものには「（読んだだけ）」を付ける。デーモンの動きは合っていて、利用者に見せる部分がまだないなど、部分ごとに判定が異なる行は文で書く |

出どころが「推測」で今の動きが「違う」の行は、要件を決めてから直す。出どころが要件定義書の番号で、今の動きが「違う」となっている行は、実装に欠陥があることを示す。

## 起動

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| A1 | ホストのマニフェストに ppapd のブラウザ拡張の ID が書いてある | ブラウザがデーモンを起動する | デーモンがメッセージを受け付ける | S-3 | `The_extension_in_allowed_origins_is_let_in` | 合う |
| A2 | なし | 利用者がデーモンの実行ファイルを自分で起動する | 何もせずに終了する | S-3 | `Starting_without_a_caller_is_refused` | 合う |
| A3 | ホストのマニフェストがない、または読めない | ブラウザがデーモンを起動する | メッセージを受け取らずに終了する | S-3 | `A_missing_manifest_refuses_every_caller`、`A_manifest_that_cannot_be_read_refuses_every_caller` | 合う |
| A4 | 初めての起動で、`%LOCALAPPDATA%\ppapd` がない | ブラウザがデーモンを起動する | フォルダー、データベース、HMAC の鍵を作る | S-6 | `The_key_is_made_on_first_use_and_the_same_key_is_read_afterwards`（鍵だけ） | 合う。HMAC の鍵を作ることはテストで確かめた。起動時にフォルダーとデータベースを作ることはコードを読んだだけ |
| A5 | `rules.yaml` をまだ作っていない | 利用者がメールを開く | 配送されず、`rules.yaml` が要ることを知らされる | 推測 | `When_rules_yaml_cannot_be_read_a_message_that_needs_it_is_answered_with_an_error_and_logged`（ファイルがない場合そのもののテストはない） | デーモンは失敗を返してログに書く。利用者に見せる部分は未実装 |
| A6 | 前回起動したデーモンが ZIP の処理の途中で止まり、作業フォルダーが残っている | ブラウザがデーモンを起動する | 残った作業フォルダーを消す | 推測 | `Starting_removes_the_work_folders_a_daemon_that_stopped_partway_left` | 合う |
| A7 | HMAC の鍵のファイルが壊れている、または別の Windows アカウントで作ったものである | ブラウザがデーモンを起動する | 鍵が使えないことと直し方を知らされる | 推測 | なし | 違う（読んだだけ）。起動のたびに例外の型だけをログに書いて止まり、利用者が鍵のファイルを消すまで何も配送されない |
| A8 | データベースのファイルが、開けないほど壊れている | ブラウザがデーモンを起動する | データベースが使えないことと直し方を知らされる | 推測 | なし | 違う（読んだだけ）。A7 と同じく、起動のたびに止まる |
| A9 | 利用者がデータベースのファイルを消した | 配送済みのメールを開き直す | 空のデータベースが作られる。同じ中身のファイルは配送先に増えない | F-6.3 | `Given_the_user_deleted_the_database_after_a_delivery_when_the_same_file_of_the_same_mail_arrives_then_the_folder_gains_nothing_and_the_mail_is_delivered` | 合う。テストでは、すべてのテーブルが空かどうかまでは確かめていない |

## 添付とダウンロードの配送

When の「ファイルが届く」は、ブラウザ拡張がダウンロードフォルダーに保存されたファイルのパスを `download` で送ることをいう。

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| B1 | メールが `projects` の規則に一致する | ZIP 以外のファイルが届く | 規則が決めた配送先にファイルが置かれ、メールが配送済になる | F-5.2、F-6.1 | `Downloading_a_file_delivers_it_to_the_folder_its_mail_decides_and_records_it` | 合う |
| B2 | メールがどの規則にも一致しない | 利用者が選んだ添付が届く | `unsorted_project` の下に置かれる | §3、F-2.5 | `A_mail_matching_no_rule_goes_under_the_unsorted_project`（配送先のフォルダーを決める処理だけ） | 合う |
| B3 | なし | パスワードのない ZIP が届く | ZIP の中のフォルダー構成を保ったまま、ファイルが展開されて配送先に置かれる | R-2、§3 | `Downloading_an_unencrypted_zip_delivers_what_it_holds` | 合う |
| B4 | ZIP の中に ZIP が入っている | 外側の ZIP が届く | 中の ZIP は展開されず、ZIP のまま置かれる | F-4.5 | `Extracting_a_zip_that_holds_a_zip_writes_the_inner_zip_as_it_is` | 合う |
| B5 | ZIP の中のファイル名が CP932 で書いてある | その ZIP が届く | ファイル名が文字化けせず、ファイルが配送先に置かれる | F-4.2 | `Extracting_a_zip_without_the_utf8_flag_reads_its_names_as_cp932` | 合う |
| B6 | 配送先に同じ名前で中身の違うファイルがある | ファイルが届く | 前からあるファイルは残り、届いたファイルは `_1` のような連番の名前で置かれる | F-6.3 | `A_file_already_in_the_destination_is_kept_and_the_delivered_one_gets_the_next_number`（ZIP から展開したファイルの場合） | 合う |
| B7 | 配送先に同じ名前で同じ中身のファイルがある | 別のメールから同じファイルが届く | ファイルは増えず、そのメールも配送済になる | F-6.3 | `A_file_another_mail_already_delivered_with_the_same_content_is_not_copied_again` | 合う |
| B8 | メールのファイルを配送してある | 同じメールを開き直し、同じファイルが届く | 何も増えない | F-6.5 | `Downloading_the_same_file_of_the_same_mail_again_delivers_nothing_more` | 合う |
| B9 | 配送先に書き込めない（共有フォルダーにつながらない、権限がない） | ファイルが届く | 配送されなかったことを知らされ、配送先には何も残らない。配送先に書き込めるようになってからメールを開き直すと配送される | F-4.8（配送先にその ZIP のものを何も残さないこと）、ほかは推測 | `A_zip_failing_partway_leaves_no_folder_behind_and_is_answered_with_an_error`（ZIP の中身が壊れていて、展開の途中で失敗した場合に配送先に何も残らないことだけ） | デーモンは失敗を返してログに書く。利用者に見せる部分は未実装。ZIP 以外のファイルで、コピーの途中で失敗したときに書きかけが残らないかは未確認 |
| B10 | なし | ダウンロードフォルダーの外を指すパスが届く | 配送しない | F-5.1 | `A_download_outside_the_download_folder_is_refused_and_nothing_is_delivered`、`A_path_through_a_junction_under_the_download_folder_to_a_folder_outside_is_refused` | 合う |
| B11 | パスワードのない ZIP が壊れている | その ZIP が届く | 配送先に何も残らず、配送できなかったことがメール一覧でわかる | F-4.8、一覧の表示は推測 | `Extracting_an_entry_whose_crc_does_not_match_its_data_fails_and_leaves_nothing` | 違う（読んだだけ）。何も残さないところは合う。メールの状態は「扱っていない」のままで、失敗したメールと開いていないメールを一覧で見分けられない |
| B12 | 名前が `.zip` で終わるが ZIP ではないファイル | そのファイルが届く | そのまま配送されるか、ZIP として読めないことを知らされる | 推測 | なし | 未確認。コードを読むかぎり、配送されず、失敗が返り、ログには要求の種類と例外の型が残る。動かして確かめていない |
| B13 | ダウンロードフォルダーに、前に届いた同じ名前のファイルが残っている | 別のメールから同じ名前のファイルが届く | 添付の元の名前で配送される | 推測 | なし | 未実装の部分で決まる。ブラウザが `名前 (1).pdf` のように名前を変えて保存すると、デーモンはその名前のまま配送する |
| B14 | 件名から取ったプロジェクト名や送信者ドメインに、フォルダー名に使えない文字がある | ファイルが届く | 使えない文字を直した名前のフォルダーに置かれる | §6.2 | `A_project_name_from_the_subject_is_made_a_safe_folder_name_under_the_root`、`A_sender_domain_is_made_a_safe_folder_name_too` | 合う |
| B15 | この PC の時刻での受信日が、協定世界時での受信日の翌日である | ファイルが届く | この PC の日付のフォルダーに置かれる | §3（受信日ごとのフォルダーに置くこと）、この PC の時刻で受信日を決めることは推測 | `The_date_is_the_day_on_this_pc_and_not_the_day_on_the_clock_the_time_was_written_in` | 合う |
| B16 | 配送先のフォルダーに `報告書.pdf` はなく、同じ中身の `報告書_1.pdf` がある | 別のメールから同じファイルが届く | ファイルは増えず、そのメールも配送済になる | F-6.3 | `Given_only_a_numbered_file_holds_the_same_content_when_another_mail_brings_the_file_then_the_folder_gains_nothing_and_the_mail_is_delivered` | 合う |

## PPAP

「ZIP のメール」はパスワード付き ZIP が添付されたメール、「パスワードのメール」は本文にパスワード候補があるメールをいう。

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| C1 | 対応するパスワードのメールをまだ開いていない | ZIP のメールを開く | ZIP は配送されず、メールが待機中になる | F-3.2 | `An_encrypted_zip_without_its_password_waits_and_nothing_is_delivered_yet` | 合う |
| C2 | ZIP が待機中である | 対応するパスワードのメールを開く | 解凍したファイルと、パスワードを外した同じ名前の ZIP が配送先に置かれる | F-3.3、F-4.4 | `A_zip_mail_first_then_its_password_mail_delivers_the_zip_with_a_copy_without_the_password` | 合う |
| C3 | 対応する ZIP のメールをまだ開いていない | パスワードのメールを開き、あとで ZIP のメールを開く | ZIP のメールを開いたときに配送され、保存してあった候補は消える | F-3.6 | `A_password_mail_first_waits_and_its_zip_mail_then_delivers_and_the_candidates_are_dropped` | 合う |
| C4 | パスワード候補が複数ある | パスワードのメールを開く | 候補を順に試し、どれかで開けば配送される | F-3.5 | `Candidates_are_tried_in_turn_until_one_opens_the_zip` | 合う |
| C5 | ZIP が待機中である | 待機中の ZIP を開ける候補を含まないパスワードのメールを開く | ZIP のメールが解凍失敗になり、配送先に何も残らない。あとで正しいパスワードを含むパスワードのメールを開くと、待機中の ZIP が配送される | F-3.5、F-4.8 | `When_every_candidate_fails_the_zip_waits_for_a_new_password_mail_and_leaves_nothing_behind`、`A_zip_whose_passwords_all_failed_is_offered_again_to_a_new_password_mail` | 合う |
| C6 | 候補が 11 個以上ある | パスワードのメールを開く | 10 個までを試す | F-3.5 | `The_tenth_candidate_is_still_tried`、`Candidates_past_the_tenth_are_not_tried_and_only_their_number_is_logged` | 合う |
| C7 | ZIP が待機中に、利用者がダウンロードフォルダーの ZIP を消した、または別のファイルで置き換えた | パスワードのメールを開く | ZIP は解凍されず、ZIP のメールが不一致になる | F-3.4 | `A_zip_removed_while_it_waited_shows_mismatch`、`A_zip_changed_while_it_waited_is_not_extracted_and_shows_mismatch` | 合う |
| C8 | ZIP のメールが不一致になっている | ZIP のメールを開き直して ZIP を保存し直し、パスワードのメールも開き直す | 配送される | 推測 | なし | 合う（読んだだけ） |
| C9 | ZIP のメールとパスワードのメールの受信日時が 24 時間より離れている | 両方を開く | ペアにならない | F-3.1 | `A_password_mail_received_more_than_24_hours_after_the_zip_mail_does_not_pair` | 合う |
| C10 | 2 通の受信日時の差は 24 時間以内で、利用者が開くのは受信の何日もあとである | 両方を続けて開く | ペアになり、配送される | F-3.2 | `A_zip_mail_and_its_password_mail_both_opened_days_after_they_arrived_still_pair` | 合う |
| C11 | ZIP のメールとパスワードのメールは、送信者が同じ組織の別の人で、会話も異なる。2 通の受信日時の差は 1 時間以内である | 両方を開く | ペアになり、配送される | F-3.1 | `The_same_organization_alone_pairs_only_within_one_hour`（ペアの相手に選ばれることだけ） | 合う |
| C12 | パスワード付き ZIP とそのパスワードが、同じ 1 通のメールにある | そのメールを開く | 解凍して配送される | 推測 | なし | 違う（読んだだけ）。同じメールに含まれる ZIP とパスワード候補はペアにしないので、ZIP は待機中のままになり、24 時間たつと記録が消える |
| C13 | 1 通のパスワードのメールに、2 つの ZIP のそれぞれの正しいパスワードが書かれている。2 つの ZIP は、別々のメールに添付されているか、同じメールに添付されている。片方の ZIP はそのパスワードのメールの候補で配送済みで、もう片方はその配送後に届いて待機中である | パスワードのメールを開き直す | 待機中の ZIP も配送される | 推測（F-3.7 は、開き直したときに解凍を試さないと定めている） | `Reopening_a_password_mail_that_came_first_and_was_used_leaves_its_state_as_it_was`（ZIP が 1 つの場合に、パスワードのメールを開き直してもそのメールの状態が変わらないことだけ） | 違う（読んだだけ）。開き直しても試さないので、あとから届いた ZIP は待機中のままになり、24 時間たつと記録が消える |
| C14 | パスワードのメール A と B を先に開き、どちらも待機中だった。その後、ZIP のメール A を開くと、添付の ZIP がパスワードのメール A の候補で開き、配送された | ZIP のメール B を開き、パスワードのメール B を開き直す | ZIP のメール B が配送される | F-6.4。「パスワードメールの候補で ZIP を開いたとき」のパスワードメールを、ZIP を開いた候補を持つメールと読んだ | `Given_two_password_mails_waiting_when_the_candidate_of_one_opens_the_zip_then_reopening_the_other_waits_for_its_own_zip`（パスワードのメール A だけが ZIP のメール A の添付を開いたものとして記録され、ZIP のメール B を開かずにパスワードのメール B を開き直すと、その候補が再び待機中になること）、`Given_one_of_two_waiting_password_mails_opened_its_zip_when_the_other_zip_mail_is_opened_and_the_other_password_mail_reopened_then_the_other_zip_is_delivered`（ZIP のメール B を開いてからパスワードのメール B を開き直すと、ZIP のメール B が配送されること） | 合う |
| C15 | ZIP のメールとパスワードのメールのうち、片方だけを開いていて、そのメールが待機中である。配送先には書き込めない | もう片方のメールを開き、正しいパスワードで ZIP が開く | ZIP は配送されず、先に開いたメールは待機中のまま残る | F-3.5、F-4.8 | `A_copy_failing_with_the_right_password_is_an_error_and_the_zip_still_waits`、`A_copy_failing_after_the_password_mail_came_first_keeps_its_candidates`（失敗が返ることと、先に開いたメールが待機中のままであることだけ） | 合う |
| C16 | ZIP が待機中に、利用者が `rules.yaml` の規則を変えた | パスワードのメールを開く | 新しい規則が決めた配送先に置かれる | 推測 | なし | 違う（読んだだけ）。ZIP が届いたときに決めた配送先に置かれる |
| C17 | ZIP が待機中に、利用者が `rules.yaml` の `download_dir` を変えた | パスワードのメールを開く | 元の場所にある ZIP が解凍されるか、解凍できない理由が正しく示される | 推測 | なし | 違う（読んだだけ）。ZIP は変わっていないのに不一致になり、そのあとは試されない |
| C18 | パスワードのメールの候補で ZIP を配送してある | そのパスワードのメールを開き直す | 待機中にならない | F-3.7 | `Reopening_a_password_mail_whose_zip_came_first_and_was_delivered_leaves_its_state_as_it_was` | 合う |
| C19 | 保存してあるパスワード候補を Windows が復号できない（Windows のパスワードを管理者が作り直したあとなど） | ZIP のメールを開く | 候補が使えないことを知らされる | 推測 | `Candidates_dpapi_cannot_open_are_skipped_and_states_are_read_without_decrypting` | 違う（読んだだけ）。その候補を黙って飛ばす。パスワードのメールは、記録が消えるまで待機中と表示される |
| C20 | メールに添付された ZIP は 1 つで、その ZIP は解凍失敗か不一致になっていて、待機中のパスワード候補はない | ZIP のメールを開き直し、同じ ZIP がもう一度届く | ZIP のメールが待機中に戻り、デーモンが ZIP を記録し直した時点から 24 時間を数え直す | 推測 | なし | 合う（読んだだけ） |
| C21 | パスワードのメールとペアになる条件（F-3.1）を満たす ZIP はあるが、すべて不一致になっている | パスワードのメールを開く | 不一致の ZIP にはパスワード候補を試さず、パスワードのメールが待機中になる | 推測 | なし | 合う（読んだだけ） |

## ブロックした ZIP

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| D1 | ZIP に、決められたフォルダーの外へ書き出す名前のエントリがある | その ZIP が届く | 何も展開されず、配送先に理由を書いたテキストファイルが置かれ、メールがブロックになる | F-4.3、F-4.7 | `Downloading_a_zip_that_climbs_out_is_blocked_with_its_notice_and_the_mail_shows_blocked` | 合う |
| D2 | ZIP を展開すると 2 GiB を超える、またはエントリが 1 万個を超える | その ZIP が届く | 何も配送されず、配送先に理由を書いたテキストファイルが置かれる | F-4.6、F-4.7 | `A_zip_past_the_extraction_limits_is_not_repacked_and_leaves_only_its_size_notice`、`Extracting_past_the_byte_limit_removes_what_this_zip_wrote_and_keeps_what_was_there` | 合う |
| D3 | ZIP のファイルは 1 万個以下で、フォルダーを合わせると 1 万個を超える | その ZIP が届く | テキストファイルを読むと、フォルダーも数に入ることがわかる | F-4.7 | `A_zip_blocked_for_its_size_gets_the_size_notice`、`The_size_notice_tells_that_folders_count_toward_the_ten_thousand_as_the_limit_counts_them` | 合う |
| D4 | ZIP のエントリが 1 万個を超える | その ZIP が届く | テキストファイルに書いてあることが、起きたことと合っている | 推測 | なし | 違う（読んだだけ）。エントリ数の上限を超えて処理を止めたときは何も展開していないが、テキストファイルには「途中まで展開したファイルは消してあります」と書いてある。この文も要件定義書の「blocked.txt の中身」が定めている |
| D5 | なし | ZIP がブロックされる | トースト通知が出る | F-4.7 | なし | 未実装 |
| D6 | パスワード付きの ZIP に、決められたフォルダーの外へ書き出す名前のエントリがあり、ZIP は待機中である。配送先に `<ZIP の名前>.blocked.txt` を置けない | パスワードのメールを開く | ZIP は解凍失敗にならず、待機中のまま残る。ZIP のパスと理由がログに残る | F-4.3、待機中のまま残ることは推測 | `Given_the_notice_of_a_blocked_zip_cannot_be_written_when_its_password_mail_arrives_then_the_zip_still_waits_and_its_path_and_reason_are_logged` | 合う |
| D7 | D6 の ZIP のほかに、同じパスワードで開ける ZIP が待機中で、そちらは配送先に書き込める | パスワードのメールを開く | D6 の ZIP は待機中のまま残り、もう片方の ZIP は配送される | 推測 | `Given_two_zips_wait_and_the_notice_of_the_newer_cannot_be_written_when_their_password_mail_arrives_then_the_older_is_delivered` | 合う |
| D8 | パスワードのない ZIP に、決められたフォルダーの外へ書き出す名前のエントリがある。配送先に `<ZIP の名前>.blocked.txt` を置けない | その ZIP が届く | 失敗が返り、ZIP のパスと理由がログに残る | F-4.3、失敗が返ることは推測 | `Given_the_notice_of_an_unencrypted_zip_cannot_be_written_when_it_is_blocked_then_its_path_and_reason_are_logged` | 合う |

## 配送状態と配送先を開く操作

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| E1 | なし | メール一覧を表示する | メールごとの状態が返る | F-2.1 | `Status_gives_the_state_of_each_mail` | 合う。バッジの表示は未実装 |
| E2 | 1 通のメールに状態が複数ある | メール一覧を表示する | ブロック、不一致、解凍失敗、待機中、配送済の順で先のものが 1 つ返る | F-2.4 | `A_message_with_a_blocked_zip_is_blocked_even_when_its_other_files_were_delivered`、`Each_state_is_shown_before_every_state_after_it_in_the_order_of_the_requirements` | 合う |
| E3 | メールが配送済である | バッジをクリックする | 配送先フォルダーがエクスプローラーで開く | F-2.3、S-5 | `Reveal_opens_the_delivery_folder_the_ledger_recorded_for_the_mail` | 合う |
| E4 | メールのファイルを何も配送していない | バッジをクリックする | 何も開かない | S-5 | `Reveal_of_a_mail_never_delivered_opens_nothing` | 合う |
| E5 | 利用者が配送先フォルダーを消した、または移した | バッジをクリックする | 何も開かず、フォルダーがないことを知らされる | 推測 | `Reveal_of_a_delivery_folder_the_user_has_since_removed_opens_nothing` | デーモンは失敗を返す。利用者に見せる部分は未実装 |
| E6 | 利用者が配送済みのファイルを消した、または移した | メールを開き直す | 配送しない | F-6.5 | `Downloading_the_same_file_of_the_same_mail_again_after_the_user_removed_it_delivers_nothing` | 合う。配送台帳に記録があれば、配送先にファイルがなくても配送しない。移した場合も同じだが、テストで確かめているのは消した場合だけ。もう一度配送させる操作は要件定義書にない |
| E7 | 規則を変える前と後で、同じメールのファイルを別々のフォルダーに配送した | バッジをクリックする | どちらかの配送先が開く | 推測 | なし | 合う（読んだだけ）。あとで配送したほうだけが開く |

## rules.yaml の編集

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| G1 | デーモンが動いている | `rules.yaml` を書き換えて保存し、メールを開く | ブラウザを再起動しなくても、新しい規則で配送される | 推測 | なし | 合う（読んだだけ） |
| G2 | `rules.yaml` が YAML として読めない、定義のないキーがある、必須の値がない、型のタグがある、のいずれかに当てはまる | メールを開く | 配送されず、`rules.yaml` のどこが悪いかを知らされる | 推測 | `A_file_that_is_not_yaml_is_refused`、`A_key_the_requirements_do_not_define_is_refused`、`A_file_missing_a_required_key_is_refused`、`A_file_with_a_type_tag_is_refused` | デーモンは理由をログに書いて失敗を返す。利用者に見せる部分は未実装 |
| G3 | `subject_regex` が正規表現として誤っている | メールを開く | 配送されず、`rules.yaml` の正規表現が誤っていることを知らされる | 推測 | なし | 違う（読んだだけ）。誤った規則まで照合が進んだメールだけが失敗し、ログには日時と要求の種類と例外の型しか残らない。それより上の規則に一致するメールは配送される |
| G4 | `subject_regex` の照合が 100 ミリ秒を超える | メールを開く | その規則は一致しなかったものとして次の規則へ進む | §6.2 | `A_rule_whose_match_runs_past_the_time_limit_counts_as_not_matching_and_is_reported` | 合う |
| G5 | `project` の `{Capture:n}` が、`subject_regex` にない番号を指している | メールを開く | `rules.yaml` の誤りを知らされる | 推測 | なし | 違う（読んだだけ）。その部分が空になり、名前全体が空なら `_` という名前のフォルダーに配送される |
| G6 | `projects_root` が相対パスである | メールを開く | デーモンが相対パスを拒むか、決まった場所を起点にして相対パスを解釈する | 推測 | なし | 違う（読んだだけ）。デーモンの起動時のカレントディレクトリを起点にする |
| G7 | `projects_root` や `download_dir` に `%USERPROFILE%` のような環境変数がある | メールを開く | 環境変数を展開したフォルダーを使う | `download_dir` は §6.1 の例、`projects_root` は推測 | `Environment_variables_in_the_folders_are_expanded`、`Environment_variables_in_the_projects_root_are_expanded` | 合う |
| G8 | 規則と件名から決まる配送先が、プロジェクトルートの外になる | ファイルが届く | 配送しない | §6.2 | `A_folder_that_resolves_outside_the_projects_root_is_refused` | 合う |
| G9 | `download_dir` が相対パスである | ファイルが届く | デーモンが相対パスを拒むか、決まった場所を起点にして相対パスを解釈する | 推測 | なし | 違う（読んだだけ）。G6 と同じく、デーモンの起動時のカレントディレクトリを起点にする |

## 利用者が ppapd のファイルに触る操作

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| H1 | ファイルを配送してある | 利用者がダウンロードフォルダーの元のファイルを消す | 配送済みのファイルと状態は変わらない | 推測 | なし | 合う（読んだだけ） |
| H2 | 利用者が別のソフトで `ppapd.log` を開いていて、ほかのプログラムがこのファイルに書き込めない | 配送で失敗が起きる | デーモンは動き続ける | 推測 | `Given_the_log_cannot_be_written_when_a_request_fails_then_it_is_answered_with_an_error`、`Given_the_log_cannot_be_written_when_a_zip_is_blocked_then_the_block_is_recorded_and_the_next_file_is_delivered` | 合う。書き込めなかった失敗はログに残らない |

## 中断と同時の操作

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| I1 | デーモンが ZIP を配送先へコピーしている | 利用者がブラウザを閉じる | 配送先に書きかけのファイルが残らない。次にメールを開くと配送される | F-4.8 | `Starting_removes_the_work_folders_a_daemon_that_stopped_partway_left`（作業フォルダーだけ） | 未確認。ブラウザがコピーの途中でデーモンを止めるかは、ブラウザ拡張ができるまで確かめられない。コピーの途中でデーモンを止めたときに配送先に書きかけのファイルが残るかは、まだ確かめていない |
| I2 | なし | メッセージの途中でブラウザからの入力が切れる | デーモンは理由をログに書いて止まる | 推測 | `Input_ending_inside_a_message_stops_the_loop_and_is_logged` | 合う |
| I3 | Chrome と Edge、または 2 つのプロファイルで Outlook を開いていて、デーモンが 2 つ動いている | 両方で同じメールを開く | ファイルは 1 つだけ配送され、どちらの一覧でも配送済になる | 推測 | `Starting_keeps_the_work_folder_another_daemon_is_using`（作業フォルダーだけ） | 未確認。2 つのデーモンが同じデータベースに同時に書く場合を確かめていない |
| I4 | 2 台の PC が同じ共有フォルダーを配送先にしている | 両方の PC で同じメールを開く | 同じ中身のファイルは増えない | F-6.3 | `Given_another_pc_delivered_a_file_to_a_shared_folder_when_this_pc_gets_the_same_file_of_the_same_mail_then_the_folder_gains_nothing`、`Given_another_pc_delivered_a_zip_to_a_shared_folder_when_this_pc_gets_the_same_zip_of_the_same_mail_then_the_folder_gains_nothing`、`Given_another_pc_delivered_an_encrypted_zip_to_a_shared_folder_when_this_pc_opens_the_same_two_mails_then_the_folder_gains_nothing` | 合う。配送状態は PC ごとに持つ |
| I5 | メール一覧に大量のメールがある | 一覧を表示し、状態の応答が 1 MB を超える | デーモンは動き続ける | 推測 | `A_reply_beyond_what_chrome_accepts_from_a_host_is_refused_and_nothing_is_written`（応答を書かないことだけ） | 違う（読んだだけ）。デーモンがメッセージの読み取りをやめて終了する。一度に問い合わせる数はブラウザ拡張が決めるので、起きるかどうかは未実装の部分による |
| I6 | 2 台の PC が同じ共有フォルダーを配送先にしている | 1 台目の PC がファイルをコピーしている間に、2 台目の PC で同じメールを開き、1 台目の PC のコピーが F-6.3 の待ち時間内に終わる | 同じ中身のファイルは増えない | F-6.3 | `Given_another_writer_has_made_the_file_and_is_still_writing_it_when_the_same_file_is_placed_then_the_folder_ends_with_one_file` | 合う。テストでは、1 台のディスク上で、別の処理が書き込みのために開いたままのファイルに対してコピー処理を実行している。2 台の PC と実際の共有フォルダーでは確かめていない |

## 何もしないとき

| 番号 | Given | When | Then | 出どころ | テスト | 今の動き |
| --- | --- | --- | --- | --- | --- | --- |
| J1 | ZIP が待機中である | デーモンが記録してから 24 時間たつ | 待機の記録が消える。ZIP はダウンロードフォルダーに残る | F-3.2 | `A_zip_record_kept_more_than_24_hours_is_dropped` | 合う |
| J2 | パスワード候補が待機中である | デーモンが候補を記録してから 24 時間を超えて動き続け、その間にメッセージが届かない | パスワード候補の記録が消える | F-3.6 | `Given_password_candidates_wait_and_no_message_arrives_when_more_than_24_hours_pass_then_they_are_gone`、`Records_kept_more_than_24_hours_are_purged_however_recently_their_mail_was_received`、`Given_the_started_daemon_holds_waiting_password_candidates_when_more_than_24_hours_pass_without_a_message_then_its_timer_deletes_them` | 合う。1 分ごとに記録を調べる。メッセージへの応答中はその回を飛ばすが、応答を始めるときにも期限を過ぎた記録を消す。テストではデーモンを起動して実際のタイマーを短い間隔で動かし、時計を進めた後はメッセージを送らず、別のデータベース接続からテーブルに記録が残っていないことを確かめた |
| J3 | パスワード候補が待機中である | 利用者がブラウザを閉じ、24 時間より長く開かない | 次にブラウザがデーモンを起動したとき、最初のメッセージを読む前にパスワード候補の記録が消える | F-3.6 | `Given_password_candidates_recorded_more_than_24_hours_before_when_the_daemon_starts_then_they_are_gone_before_any_message`、`Given_password_candidates_recorded_more_than_24_hours_before_when_the_daemon_is_started_and_gets_no_message_then_they_are_gone` | 合う。デーモンが何日止まっていても、次の起動まで記録はデータベースに残る。候補はこの Windows ユーザー用に暗号化されている。F-3.6 にはデーモンの停止中にどうするかは書かれていない。テストではタイマーなしでデーモンを起動し、メッセージを何も送らないうちに記録が消えることも確かめた。テストで確かめたのは、テーブルに記録が残っていないことだけ |
| J4 | 待機の記録が 24 時間で消えた | ZIP のメールとパスワードのメールを開き直す | 配送される | 推測 | なし | 合う（読んだだけ） |

## ブラウザ拡張の操作

ブラウザ拡張はまだないので、どの行も今の動きは「未実装」で、テストはない。

| 番号 | Given | When | Then | 出どころ |
| --- | --- | --- | --- | --- |
| K1 | メールが `projects` の規則に一致する | メールを開く | 添付が自動でダウンロードされ、配送される | F-1.2、F-1.8 |
| K2 | メールがどの規則にも一致しない | メールを開く | 添付はダウンロードされず、添付の近くに「プロジェクトフォルダへ配置して展開」の操作が出る | F-1.8、F-2.5 |
| K3 | K2 の操作が出ている | 添付の 1 つでその操作を押す | 押した添付だけが配送される | F-2.5 |
| K4 | 利用者が Outlook のサイトに自動ダウンロードを許可していない | 添付が 2 つ以上あるメールを開く | 2 つ目からが配送されないことと、許可のしかたを知らされる | 推測 |
| K5 | メールの本文にダウンロードリンクがある | リンクをクリックし、リンク先でダウンロードする | ダウンロードしたファイルが、そのメールの配送先に置かれる | F-1.7 |
| K6 | ダウンロードがどのメールの本文のリンクからも始まっていない | 利用者がブラウザでファイルをダウンロードする | デーモンへ送られず、ダウンロードフォルダーに残る | F-1.7 |
| K7 | 添付のダウンロードが始まっている | 利用者がダウンロードを取り消す、またはダウンロードが失敗する | 配送されず、メールを開き直すとやり直せる | 推測 |
| K8 | 添付のダウンロードが終わっていない | 利用者が別のメールに切り替える | 前のメールの添付は、前のメールの配送先に置かれる | 推測 |
| K9 | 同じメールを 2 つのタブで開いている | 両方のタブで添付がダウンロードされる | ファイルは 1 つだけ配送される | F-6.5 |
| K10 | メールが配送済、待機中、解凍失敗、不一致、ブロックのどれかである | メール一覧を表示する | 状態に合うバッジが 1 つ出る | F-2.2、F-2.4 |
| K11 | なし | 配送が終わる | トースト通知が出る | 推測（§9 はトースト通知を作る範囲に入れているが、配送が終わったときに出すとは定めていない） |
| K12 | 本文のパスワードが既定のパターンに合わない書き方である | 利用者がパスワードのパターンを追加する | 追加したパターンで候補が拾われる | F-1.3 |
| K13 | デーモンが止まっている、または導入されていない | メールを開く | ppapd が動いていないことを知らされる | 推測 |
