# Ashby

Ashby 是一个独立运行的桌面辅助工具，可在程序启动前管理本地会话数据并准备运行环境，用于备份并写入所选会话记录、按需加载相关本地组件，以及启动目标程序。

Ashby is a standalone desktop utility that manages local session data and prepares the runtime environment before a program starts. It backs up and writes the selected session record, loads related local components as needed, and launches the target program.

## 特性

## Features

- 单文件独立运行，无需安装额外组件或运行库

- Runs as a single standalone executable without additional components or runtime dependencies

- 读取、整理并管理本地保存的会话记录与配置

- Reads, organizes, and manages locally stored session records and configuration

- 启动前自动备份并写入所选会话数据，运行期间不切换状态

- Backs up and writes the selected session data before launch and keeps state unchanged while running

- 不修改目标程序本体文件，相关处理均在本地完成

- Does not modify the target program's own files; all related processing is performed locally

- 根据所选目录自动识别所需程序路径，并提供多种界面主题

- Automatically resolves the required program path from the selected directory and includes multiple interface themes

## 使用

## Usage

从发布页获取可执行文件后直接运行，按照界面提示选择目录并启动即可。程序会自动完成本地备份与启动前准备。

Download the executable from the releases page and run it directly, then follow the on-screen instructions to select a directory and launch. The utility handles local backup and pre-launch preparation automatically.

## 说明

## Note

本仓库用于项目介绍与发布说明，具体内容以实际发布为准；程序不收集、不上传用户数据，核心功能离线可用。

This repository is used for project overview and release notes; actual contents are subject to the published repository. The utility does not collect or upload user data, and its core functions work offline.

## 免责声明

## Disclaimer

**特别提示**

**Special Notice**

本程序（名称：Ashby，以下简称 “本工具”）为非官方第三方辅助程序。使用前请完整阅读本声明；一旦下载、运行、导入数据或调用本工具的任何功能，即视为你已阅读、理解并不可撤销地同意本声明全部内容。如不同意任何一条，请立即停止使用并删除本工具。

This program (name: Ashby, hereinafter the "Tool") is an unofficial third-party utility. Please read this disclaimer in full before use. By downloading, running, importing data, or using any function of this Tool, you acknowledge that you have read, understood, and irrevocably agreed to all terms of this disclaimer. If you disagree with any part, stop using the Tool immediately and delete it.

一、工具性质与非官方声明

1. Nature of the Tool and Non-Official Statement

本工具免费提供，仅用于个人学习、技术交流及合法拥有的本地或自建测试环境。本工具与任何游戏、平台、服务提供方、内容提供方及其关联公司均无任何隶属、合作、授权、认可或支持关系，不代表上述任何主体，也不得被解释为获得其许可。本声明不构成对任何违法、违规或违反第三方规则行为的授权、鼓励或纵容。

The Tool is provided free of charge and is intended only for personal study, technical exchange, and lawful local or self-built testing environments. The Tool has no affiliation, cooperation, authorization, endorsement, or support relationship with any game, platform, service provider, content provider, or their affiliates. It does not represent any such party and must not be construed as having their permission. Nothing in this disclaimer authorizes, encourages, or condones any unlawful, non-compliant, or rule-violating conduct.

二、免费声明

2. Free of Charge

本工具不收取任何费用，不提供付费版本、有偿服务或任何形式的商业代理。任何以本工具名义收费、要求转账、索要账号密码或验证码的行为均与作者无关，请注意甄别，谨防受骗。作者不授权任何第三方以本工具名义进行商业活动或作出任何承诺。

The Tool charges no fees and does not offer paid versions, paid services, or any form of commercial agency. Any request for payment, transfer, account password, or verification code in the name of the Tool is unrelated to the author; please verify carefully and guard against fraud. The author does not authorize any third party to conduct commercial activities or make commitments in the name of the Tool.

三、合法使用与合规责任

3. Lawful Use and Compliance

你承诺仅将本工具用于合法目的，并自行确保使用行为符合所在地法律法规及第三方规则。作者不提供任何法律、合规或使用建议，不保证本工具在你所在地区或所使用环境中的合法性、合规性或可用性；你应在使用前自行确认，并自行承担全部合规责任。未成年人应在监护人陪同下阅读本声明并取得监护人同意后使用。

You undertake to use the Tool only for lawful purposes and to ensure that your use complies with applicable laws and third-party rules. The author provides no legal, compliance, or usage advice and does not guarantee the legality, compliance, or availability of the Tool in your region or environment. You must verify this before use and bear all compliance responsibility. Minors must read this disclaimer with and obtain consent from a guardian before use.

四、数据、凭据与用户间纠纷

4. Data, Credentials, and Disputes

你导入、保存、分享或使用的所有数据、文件及凭据必须来源合法且你有权使用。本工具按现有实现采取本地存储及日志处理措施，但作者不保证不会产生缓存、日志、备份或其他本地残留数据，不保证相关数据绝对安全、不被规避、不被破坏、不被还原、不被第三方获取或绝不在任何情况下外泄。因使用第三方数据、来源不明文件或第三方服务产生的风险与纠纷，由你自行承担，与作者无关；第三方之间的账号归属、找回、财产纠纷等由当事人自行解决，作者不参与也不承担任何责任。

All data, files, and credentials that you import, store, share, or use must be lawfully sourced and authorized for your use. The Tool applies local storage and logging measures based on its current implementation, but the author does not guarantee that the Tool will not generate caches, logs, backups, or other local residual data, nor that such data will be absolutely secure, immune to circumvention, corruption, restoration, third-party access, or disclosure under any circumstances. Risks and disputes arising from third-party data, files of unknown origin, or third-party services shall be borne solely by you and are unrelated to the author; disputes among third parties regarding ownership, recovery, or property shall be resolved by the parties involved, and the author does not participate in or assume any liability.

五、功能行为与风险自担

5. Functional Behavior and Assumption of Risk

本工具在运行过程中可能读取、备份、修改或删除本地文件，加载或调整相关组件，启动本机服务，修改网络请求、接口地址或启动参数，访问第三方服务及版本更新地址。上述行为可能导致程序无法启动、闪退、数据损坏或丢失、配置异常、网络异常、账号受限或封禁、设备故障及其他直接或间接损失。是否使用本工具及如何使用由你自行判断，你应自行备份相关数据并承担全部使用风险。

During operation, the Tool may read, back up, modify, or delete local files; load or adjust related components; start local services; modify network requests, endpoint addresses, or launch parameters; and access third-party services and update addresses. Such behavior may cause the program to fail to start, crash, corrupt or lose data, cause configuration or network anomalies, account restrictions or bans, device failure, or other direct or indirect losses. Whether and how to use the Tool is entirely your decision; you should back up relevant data and bear all usage risks.

六、第三方服务与不可抗力

6. Third-Party Services and Force Majeure

本工具涉及的任何第三方服务、内容、下载地址及更新源均由第三方提供，作者不控制也不保证其真实性、完整性、安全性、合法性、准确性、持续可用性或未被篡改。因接口变更、服务中断、网络故障、平台限制、设备故障、不可抗力或其他非作者所能控制的原因导致无法使用或产生损失的，作者不承担任何责任，也不承诺恢复、退款或补偿。

Any third-party services, content, download addresses, and update sources involved in the Tool are provided by third parties. The author does not control and does not guarantee their authenticity, completeness, security, legality, accuracy, continued availability, or freedom from tampering. If the Tool becomes unavailable or losses occur due to interface changes, service interruptions, network failures, platform restrictions, device failures, force majeure, or other causes beyond the author's control, the author assumes no liability and makes no commitment to recovery, refunds, or compensation.

七、知识产权

7. Intellectual Property

相关名称、图标、素材及内容的权利归各自权利人所有。本工具不提供侵犯他人合法权益的内容，也不鼓励任何侵权或不当使用行为。如权利人认为相关材料侵犯其合法权益，可联系作者处理。

Rights in relevant names, icons, materials, and content belong to their respective rights holders. The Tool does not provide content that infringes the lawful rights and interests of others and does not encourage any infringement or improper use. If a rights holder believes that relevant materials infringe its lawful rights, it may contact the author.

八、隐私与本地数据

8. Privacy and Local Data

本工具可能在本机生成日志、缓存、备份文件及配置记录。作者不保证上述数据绝对无痕、绝对安全或可被彻底清理；你应自行管理和清理本机数据，并妥善保管设备与数据。因设备丢失、被他人访问、系统故障、第三方软件或你自身保管不当导致的信息泄露、数据丢失或财产损失，作者不承担任何责任。

The Tool may generate logs, caches, backup files, and configuration records on your machine. The author does not guarantee that such data will leave no trace, be absolutely secure, or be completely removable. You are responsible for managing and cleaning local data and safeguarding your device and data. The author assumes no liability for information leakage, data loss, or property damage caused by device loss, access by others, system failures, third-party software, or your own improper safekeeping.

九、第三方修改版与再分发

9. Third-Party Modified Versions and Redistribution

只有作者正式发布的版本才与本声明相对应。任何从非官方渠道获取、被二次打包、修改、捆绑、附加其他程序或以其他方式改动的版本，均与作者无关；由此产生的功能异常、数据损坏、恶意程序、隐私泄露、财产损失及法律责任，作者不承担任何责任。

Only versions officially released by the author correspond to this disclaimer. Any version obtained from unofficial channels, repackaged, modified, bundled, combined with other programs, or otherwise altered is unrelated to the author; the author assumes no liability for functional abnormalities, data damage, malicious programs, privacy leakage, property loss, or legal liability arising therefrom.

十、自行修改、第三方软件与环境兼容

10. Self-Modification, Third-Party Software, and Compatibility

你自行修改本工具配置、替换文件、搭配使用第三方程序所产生的任何后果由你自行承担。作者不保证本工具与你的操作系统、安全软件、网络环境、硬件环境或第三方程序兼容；因安全软件误报、系统拦截、权限限制、环境不兼容、设备故障等导致的无法使用或损失，作者不承担任何责任，也不承担适配、修复或恢复义务。

You bear sole responsibility for any consequences of modifying the Tool's configuration, replacing files, or using it together with third-party programs. The author does not guarantee compatibility with your operating system, security software, network environment, hardware environment, or third-party programs, and assumes no liability or obligation to adapt, repair, or restore the Tool due to false positives by security software, system interception, permission restrictions, environment incompatibility, or device failures.

十一、无售后与无恢复义务

11. No After-Sales Service and No Recovery Obligation

本工具按 “现状” 提供，作者没有义务提供客服、技术支持、兼容性修复、数据恢复、损失赔偿或版本更新服务，也不保证任何功能长期可用或满足你的特定需求。

The Tool is provided "as is". The author has no obligation to provide customer service, technical support, compatibility fixes, data recovery, compensation, or version update services, and does not guarantee that any function will remain available or meet your specific requirements.

十二、免责与责任限制

12. Disclaimer and Limitation of Liability

本工具按 “现状” 及 “现有” 基础提供，不作任何明示或默示的保证。在法律允许的最大范围内，作者及与本工具有关的任何人员均不对因下载、安装、使用或无法使用本工具而产生的任何直接、间接、附带、特殊、惩罚性、后果性损失或责任负责，包括但不限于数据丢失、设备损坏、账号封禁、收益损失、商誉损失、隐私泄露、第三方索赔、法律纠纷及维权费用。若任何法律强制规定导致本声明全部或部分免责条款无法适用，作者就本工具承担的累计责任上限以你为使用本工具实际支付的费用为限；本工具完全免费，故该上限为零元。

The Tool is provided on an "as is" and "as available" basis without any express or implied warranties. To the maximum extent permitted by law, the author and any persons associated with the Tool shall not be liable for any direct, indirect, incidental, special, punitive, or consequential loss or liability arising from downloading, installing, using, or being unable to use the Tool, including but not limited to data loss, device damage, account bans, loss of profits, loss of goodwill, privacy leakage, third-party claims, legal disputes, and enforcement costs. If any mandatory law makes all or part of these liability exclusions unenforceable, the author's aggregate liability for the Tool shall be limited to the amount you actually paid to use the Tool; since the Tool is completely free, such limit is zero.

十三、责任自负与第三方索赔

13. Assumption of Liability and Third-Party Claims

你自愿承担使用本工具及第三方服务的全部风险与全部责任。如因你违反法律法规、第三方规则或本声明，或因你的使用行为、导入内容、修改行为导致任何第三方向作者提出投诉、索赔、诉讼、举报或处罚，由你负责处理并承担全部责任及费用（包括合理的律师费、诉讼费、保全费及差旅费），并应使作者完全免责。

You voluntarily assume all risks and all liability related to the use of the Tool and third-party services. If any third party, platform, or rights holder files a complaint, claim, lawsuit, report, or penalty against the author due to your violation of laws, third-party rules, or this disclaimer, or due to your use, imported content, or modifications, you shall handle it and bear all liability and costs (including reasonable attorneys' fees, litigation costs, preservation costs, and travel expenses), and shall hold the author completely harmless.

十四、声明变更与权利保留

14. Changes, Termination, and Reservation of Rights

作者可随时修改、更新、暂停或终止本工具及本声明的全部或部分内容，无需另行通知。修改后的声明自发布或随版本更新生效，你继续使用即视为接受修改内容。作者未及时行使或延迟行使本声明项下的任何权利，不构成对该权利的放弃。

The author may modify, update, suspend, or terminate all or part of the Tool and this disclaimer at any time without prior notice. Modified terms take effect upon publication or with a version update, and your continued use constitutes acceptance of the modifications. Failure or delay by the author in exercising any right under this disclaimer does not constitute a waiver of that right.

十五、可分割性与最终确认

15. Severability and Final Confirmation

若本声明任何条款被认定为无效、不合法或不可执行，该条款应在法律允许的最小范围内调整或删除，其余条款仍继续有效。本声明以中文版本为准；其他语言版本仅作参考，如有不一致，以中文版为准。点击 “同意并继续”、运行本程序或使用本工具任何功能，即表示你已完整阅读、理解并同意本声明全部内容；如不同意，请立即退出本程序并删除本工具及其产生的相关文件。

If any provision of this disclaimer is held invalid, unlawful, or unenforceable, that provision shall be adjusted or removed to the minimum extent permitted by law, and the remaining provisions shall remain in effect. The Chinese version of this disclaimer shall prevail; other language versions are for reference only, and in case of inconsistency, the Chinese version governs. By clicking "Agree and Continue", running this program, or using any function of the Tool, you represent that you have fully read, understood, and agreed to this disclaimer; if you disagree, exit the program immediately and delete the Tool and its generated files.
