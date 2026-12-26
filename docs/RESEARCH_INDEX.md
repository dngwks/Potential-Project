# V9–V13 연구 인덱스

기준일 2026-12-11 KST. 복구 ZIP SHA-256 A0CBE3C7575016C53AAE10D1317D50B7FBD22CB345B5F5DC8694BC40262CE436. ZIP과 목록 검증은 과거 실행 재현과 별개다. 복구 원본 및 실측 자료는 Git 제외 경로에 유지한다. 아래 해시는 등록 시점 파일 바이트에 대한 SHA-256이다.

| 범위 | 입력·의존성 | 결과 및 재현 경계 |
|---|---|---|
| V9-F~X | 실제 선수 원본 CSV, V9-M 팀 입력. Python, NumPy, pandas, SciPy | F~L 대응 출력 미복구, M~X 출력 보존. 그 이전 단계 원본 미확인 |
| V10-A~L | 같은 CSV, V9와 앞선 V10 코드. Python, NumPy, pandas, SciPy | 코드/출력 각 12개. J의 희소성 수정 전 별도 실행 쌍 미확인 |
| V11-A~M | 같은 CSV, V9/V10 코드, B 원장, G 출력(I 입력). Python, NumPy, pandas, SciPy | A~M 출력 있음. M은 원장 검사. B 원장 SHA는 M의 기록과 일치. 일부 코드가 원장 출력 경로에 쓰므로 향후 복사본에서만 실행 |
| V12-A~E | R4 인수인계 부록의 확률표, A 및 B2 코드 재사용, 합성 설정과 시드. Python 표준 라이브러리와 NumPy | D uncapped/failed_partial은 수정 전, stress/smoke/results는 수정 후. E smoke와 48개 완료 요약 분리. E 첫 실행 중단 후 5개 조합을 resume으로 보완. 시드별 전체 원본·명령·종료 상태 미확인 |
| V13 초기·파서 확장 | 승인 세이브 복제본, fmsave 0.18.0 격리 27.2 경기장 확장, strict | 초기 일정 실패와 181→184바이트 확장 회귀 분리. 27.1.1 기준과 비교한 결과는 parser 폴더 |
| V13 개막·8/23·9/1 | 같은 경력 구간 복제본, UI 대조, 위 격리 파서, 독립 진단 | 단일 선수 UI 양성 및 누계 집계, raw/strict 보고서 보존 대조. 개별 선수 경기 0행, 정확한 스테이지·위치 미확정 |

V9~V12의 역사적 Python·라이브러리 버전 및 원래 모든 명령은 미확인. 복구 당시 구문 검사와 참조 확인을 수행했고 이번 문서화에서 재실행하지 않았다. V13 실제 저장본은 각 manifest의 경로·원본 지문을 참조하며 재해시한 복제본은 아래 인덱스에 표시한다. 경로는 이 인덱스 기준 로컬 상대경로다. 실제 CSV·FM 저장본·재배포 조건이 불명확한 원시 자료는 위치와 해시만 공유용 인덱스로 옮긴다.

## 파일별 지문
- `05a6144c38291082f001e282098e7051da382bdf550ab7325dde5f6826a4745a` · 문서 · `.local/recovered-research-20261211/originals/G1_TECHNICAL_REVIEW.md`
- `abbdc9c51a11c71ba07c86d4f492516a9231f0bb2ce92d4e45a19c795e81152c` · 입력·원장·추출 표 · `.local/recovered-research-20261211/originals/players_data_light-2024_2025.csv`
- `243d6610693ee0ab56cf0b4b1ccc14f7b826f93b4f686cb5eb12124c679351cd` · 문서 · `.local/recovered-research-20261211/originals/PotentialProject-R4-HANDOFF.md`
- `c78cbb1bf65fa851445de17f947ae799c3da2916561e4649fb9d6151795c9d6d` · 코드 · `.local/recovered-research-20261211/originals/v10a_mid_evidence.py`
- `829903873aab8362bdb9a7c1aa91a584d97e54a0e8ff5da3443c692c7de2bcf0` · 기록 · `.local/recovered-research-20261211/originals/v10a_results.txt`
- `840a868bfb05916f4720b8aba0c1b175405c5a4d88a594be3f7c1738d2e01170` · 코드 · `.local/recovered-research-20261211/originals/v10b_overlap.py`
- `ecc89233121d5b021824a29df476e65f2328cc3ebb7f7e9c17eba996ae81e765` · 기록 · `.local/recovered-research-20261211/originals/v10b_results.txt`
- `3ac8593e68f356ecc93bf537176671b746c4911090a279b6b05acf63b3c9bc3f` · 코드 · `.local/recovered-research-20261211/originals/v10c_progression.py`
- `c37f44efbf29027a1603e5e5441f212792e10cca0adf87c460c9653975758955` · 기록 · `.local/recovered-research-20261211/originals/v10c_results.txt`
- `93ae4444afcfde1673e004ff59a2d004770a94c406f7fdc9c5b88cb65fe56f1d` · 코드 · `.local/recovered-research-20261211/originals/v10d_hierarchy.py`
- `5e339974273b521d54eca9617cb30777fe326fa4eb203c5ca1a2962c5e805325` · 기록 · `.local/recovered-research-20261211/originals/v10d_results.txt`
- `9d24e3b095f9fd70845cc7c50875643b9713d86ef7f0def129fc459a0bc402c1` · 기록 · `.local/recovered-research-20261211/originals/v10e_results.txt`
- `6793b1e71c5ddf16d26086fc96d463ff48c18635c06783476b9193411bf996c5` · 코드 · `.local/recovered-research-20261211/originals/v10e_separate.py`
- `553ec18b013804b46102884ea0c6010cb3a2d6bd446fd7b310624e14553faa64` · 코드 · `.local/recovered-research-20261211/originals/v10f_att_evidence.py`
- `091e721538499caea6c7310ebc9c2058d0714a0637ce6e6b268d032a90d8bcb9` · 기록 · `.local/recovered-research-20261211/originals/v10f_results.txt`
- `1238a59caab26b929d628af4fcdde2ff4791fbb3e4cd4a077af763817f4a6f52` · 코드 · `.local/recovered-research-20261211/originals/v10g_outcomes.py`
- `d9cf1aef14b2797d90d77f3723a435d6f41beaaf5f3735a9c144286d284d8b66` · 기록 · `.local/recovered-research-20261211/originals/v10g_results.txt`
- `c72a2f02661680062b610d675a44e674403a17520b5f0b541f008a8cf996e3e1` · 기록 · `.local/recovered-research-20261211/originals/v10h_results.txt`
- `984d29d10572e728fc1492ff95e5cdb8ec9199b60e21ec51a5f00a7f097363a2` · 코드 · `.local/recovered-research-20261211/originals/v10h_support.py`
- `a953de4d1d1b4ce19f37c00f052fb2de4bbf400be6d60e70562da8dd567040a5` · 코드 · `.local/recovered-research-20261211/originals/v10i_gk_evidence.py`
- `7de757e6acb506e0825a08917b1aaa2543c314be0afc219ab01840d061b284d3` · 기록 · `.local/recovered-research-20261211/originals/v10i_results.txt`
- `e6ef29f8e88e5e465167f1e96b1282d8bed9c2ae58cd609220e56d7caefd52de` · 코드 · `.local/recovered-research-20261211/originals/v10j_calibration.py`
- `fbef6d015cdd42cacd67558697fd4a32e8316ed4864d88e1729734d381fb4d45` · 기록 · `.local/recovered-research-20261211/originals/v10j_results.txt`
- `4506eaabcf69050a2895057f50a16ab67728021f76ecf581b71c205bddfefdc1` · 코드 · `.local/recovered-research-20261211/originals/v10k_gk_pooling.py`
- `bbfd210a10960c5c91573d2dd51d005535a310f6e7ba358f01a95fc4e794eb40` · 기록 · `.local/recovered-research-20261211/originals/v10k_results.txt`
- `0ad9fc1e0daf8f921a7f6bca27fa543660c29768ca1a6a5bbaf7f2da19e5058e` · 코드 · `.local/recovered-research-20261211/originals/v10l_gk_core.py`
- `28b289555a1c4117885f2b4e052d15efd5dc160fd1abb0667efc2f1396e76429` · 기록 · `.local/recovered-research-20261211/originals/v10l_results.txt`
- `9dbf21ed9dbe90fbca3e901115aeb4d38f930b94547c4a868c1c6219effc30f9` · 기록 · `.local/recovered-research-20261211/originals/v11a_results.txt`
- `9fbe83856e43df1198eb24b1377c3ed1d00c9b45d8c3fdb7734791b9f55ee440` · 코드 · `.local/recovered-research-20261211/originals/v11a_specialty.py`
- `92b189db5834f5400a16798b28f54afa20e0aa0754103ab585ce943e7072ee43` · 코드 · `.local/recovered-research-20261211/originals/v11b_evidence.py`
- `f051836ea1c8e5a7ae9b82d0bd04a7ccdc4971cc929c71dfe0c21a6c35ac26be` · 입력·원장·추출 표 · `.local/recovered-research-20261211/originals/v11b_evidence_ledger.csv`
- `53b75629979185c910fe03063225ea4ea0050bda510235235b09593b84df2ef4` · 기록 · `.local/recovered-research-20261211/originals/v11b_results.txt`
- `5aca1a9d3285cf0ba4fa2ef79e09b8f1b94f924fff6141a1b60cd733b7ac04b4` · 코드 · `.local/recovered-research-20261211/originals/v11c_evidence_quality.py`
- `727af747f5082833205c776d51ad855bdb72bebf061d2a082e88b0edc53d8102` · 기록 · `.local/recovered-research-20261211/originals/v11c_results.txt`
- `f0236b489acd0c9beca24579938d16bd9c010f747cdc35ac4ea34b71deb6c999` · 코드 · `.local/recovered-research-20261211/originals/v11d_opportunity.py`
- `bde3a65da3a3d47e0ebe685786ea6dfac7aaae31bebffd18b8196ac301ff49af` · 기록 · `.local/recovered-research-20261211/originals/v11d_results.txt`
- `14b5cf17f28fcd052c3272a69d22cc5f7758e4c409624d27a7bb9e04e2438edf` · 코드 · `.local/recovered-research-20261211/originals/v11e_bonus.py`
- `bffe6f1b71a289bc138d5a0b41befb10d131eaf2dc72938dec13e2e57da748a5` · 기록 · `.local/recovered-research-20261211/originals/v11e_results.txt`
- `36c8c570be21ca0a018388ec2f48dcaf64926feb86175dea86f73c22399a9b86` · 코드 · `.local/recovered-research-20261211/originals/v11f_grade_boundary.py`
- `5d798ca69ebb34add07920670b6c081d3c8739fce39a6a69ee2f0c9e0f0a962b` · 기록 · `.local/recovered-research-20261211/originals/v11f_results.txt`
- `405ff50a130cc57f74d5a76c6db7d243b11b972ab77c3200bd113edee6ac2e83` · 코드 · `.local/recovered-research-20261211/originals/v11g_fixed_reference.py`
- `aa4892c474c9572dce5044ed016d161422952360e7c88cf7e4c788084f5f1b48` · 기록 · `.local/recovered-research-20261211/originals/v11g_results.txt`
- `6cab0f61b00022f00106104d1b56fbebd51b44a21163c96bba8e4fd6a778424c` · 코드 · `.local/recovered-research-20261211/originals/v11h_grade_gates.py`
- `84bcce5597237a069249c56fdcf6e73c9b4354cb9a0838b6d6ecedeb69167955` · 기록 · `.local/recovered-research-20261211/originals/v11h_results.txt`
- `31054fcde641ca91d891e3087ffd2e5f865c05066345cea3902a27cf01fbba79` · 코드 · `.local/recovered-research-20261211/originals/v11i_reachability.py`
- `772b9536ef6b586a8bbef8120a27faad87f4c5b224fd0723a238fceaaf8fe652` · 기록 · `.local/recovered-research-20261211/originals/v11i_results.txt`
- `63afea8f4400a36ee0281130cd54feac9afa846453e9f032cbd8d20663d6beeb` · 코드 · `.local/recovered-research-20261211/originals/v11j_integrated_routes.py`
- `2e3d95ab16a04b30bc7714cdad1b6fd134e29bc78de63be1acbdea6436090c76` · 기록 · `.local/recovered-research-20261211/originals/v11j_results.txt`
- `47f2959cab2d8069bf1e1a5593e6e802683a81fe6976323ce57fff3fe91cfa64` · 코드 · `.local/recovered-research-20261211/originals/v11k_anchors.py`
- `00ff721f93ca3e113a63fefa925fb0c4b0235bafff00f8e75ceba0dcebbe64dd` · 기록 · `.local/recovered-research-20261211/originals/v11k_results.txt`
- `b5e34af4014d8d8b2bfdc445bdc4960e60e145d5567321846c567058f065ec7a` · 기록 · `.local/recovered-research-20261211/originals/v11l_results.txt`
- `a77d5efec7a28f4905d07e5f3988ae29af3c41cb30742b907260d1a805c6efb3` · 코드 · `.local/recovered-research-20261211/originals/v11l_role_anchors.py`
- `ce35061b9c9b3be78db5092c7fb070b33afd8e4bc688eb0c29898736f6f06abb` · 코드 · `.local/recovered-research-20261211/originals/v11m_closure.py`
- `ce83bb428a877d28cd27835d1d0f39b4ed58f6a6fff655ce6ea3a930a3bea079` · 기록 · `.local/recovered-research-20261211/originals/v11m_results.txt`
- `531228cb0a5ff39267aeac21b64c6d6156159fb826dc67c43bb81e0b0a860420` · 코드 · `.local/recovered-research-20261211/originals/v12a_probability.py`
- `082eaa3c1f6282527e9bfde49d600beca9a78b1694ac2aee7f6e354ba69f2786` · 기록 · `.local/recovered-research-20261211/originals/v12a_results.txt`
- `51ee9067bf232434a86d58191ed216ffef4eb13f319036bdacfd61e2aae03647` · 코드 · `.local/recovered-research-20261211/originals/v12b1_repeat.py`
- `b875cffd61c14d68fd3a8dea0f27803bbacea772ae0c4df21215af8212083431` · 기록 · `.local/recovered-research-20261211/originals/v12b1_results.txt`
- `8f5fb399271f829eae8f96e8a8ea3d29c29a84ac6694bfad6b1cb5e90a0c86c4` · 코드 · `.local/recovered-research-20261211/originals/v12b2_population.py`
- `5f15a38f5584fa098bb8658a80297775b9c024672722253cb17767b60a98bc52` · 기록 · `.local/recovered-research-20261211/originals/v12b2_results.txt`
- `9470d7c0f68c3a6855d29164d10afd0fb7f2b44ecbfe141f24e590eb8c07208a` · 코드 · `.local/recovered-research-20261211/originals/v12c_generations.py`
- `935fdb8fd20ecf7b8c64626c9666079c06f588903fe364a329bd50fb4ed51322` · 기록 · `.local/recovered-research-20261211/originals/v12c_results.txt`
- `e81adac093ca53531702d7729d9292cded7410fd762a5948193c5b3308ef80d0` · 기록 · `.local/recovered-research-20261211/originals/v12d_failed_partial.txt`
- `50dd66ddbce62395da1cf297464af71100f26064dc3485e16be6e56962190aa5` · 기록 · `.local/recovered-research-20261211/originals/v12d_results.txt`
- `df21eada903af975a6ec2c588c394f6178162a1088914370e08f1bca643db0a8` · 기록 · `.local/recovered-research-20261211/originals/v12d_smoke.txt`
- `92aa695b1aba4aef216cb558c3d889932879dbd8b70455c6a43b04ddad0a063c` · 코드 · `.local/recovered-research-20261211/originals/v12d_stress.py`
- `e8c3dbf0fc43114878099d4747c342a34ba0e55cea55e3fa681f39d80ba03025` · 코드 · `.local/recovered-research-20261211/originals/v12d_uncapped.py`
- `e69e05b48d8d6898c1fbca34ad4edc83dc86f86c1bb5d156e949d068dd6df48f` · 코드 · `.local/recovered-research-20261211/originals/v12e_balance.py`
- `92bbefa3ff90cdea6f890069504717c6bc2f6ed43105cb286f3c0565ca3949a5` · 기록 · `.local/recovered-research-20261211/originals/v12e_complete_results.txt`
- `bb8fc2c145380b9a2efbae3445b5abd98c8dbf398e20aada897d726f627b1c9a` · 코드 · `.local/recovered-research-20261211/originals/v12e_resume.py`
- `297919509f9c41a8acc17aa89034d0a5f34d60e24eb3cbb50421b0f68fe140c1` · 기록 · `.local/recovered-research-20261211/originals/v12e_smoke.txt`
- `3ffc5e1406ae3534f33836283e75d2bf078f008ac7384912f2ef2d3eb2e25657` · 코드 · `.local/recovered-research-20261211/originals/v9f_diagnostic.py`
- `14c365685e8babb2752546818b3d041798137449867239e5e86765e077fc5723` · 코드 · `.local/recovered-research-20261211/originals/v9g_gate.py`
- `1b34050a7d8376275461a85b554688608bb71b307a967946c4ce6126a3d3a3ac` · 코드 · `.local/recovered-research-20261211/originals/v9h_dual_path.py`
- `f0d41ac0500633390a1ba3cad89c09439fc663c8768b0883b20ed423cd9cc791` · 코드 · `.local/recovered-research-20261211/originals/v9i_eligibility.py`
- `2d465f6b12d162ac6fdd9f28045af6138d2ae6ca318d0f22d1c87961759e8255` · 코드 · `.local/recovered-research-20261211/originals/v9j_competence.py`
- `1e7468961de0d6bdff3c77a0a41f29bdc4a3e26b6a1aa3dee00774b9a6d20f29` · 코드 · `.local/recovered-research-20261211/originals/v9k_domain_competence.py`
- `6fd8c2c3ab7a44de063b88ad5486d35aae12828510a6e7d91a07016a7046e4fe` · 코드 · `.local/recovered-research-20261211/originals/v9l_domain_exception.py`
- `c0de7d80eeb1bd2168f4d1b63efed248ef3953c13f44161b839c587ce26ea219` · 코드 · `.local/recovered-research-20261211/originals/v9m_environment.py`
- `7bda87c138361249f27612f265bb868cd846a863a3f35bbc27c3f1a16dcb44eb` · 기록 · `.local/recovered-research-20261211/originals/v9m_results.txt`
- `764d1e831a1c3c38f586702c77225183344653dd650b8fe21986165228bb25f5` · 입력·원장·추출 표 · `.local/recovered-research-20261211/originals/v9m_team_inputs.csv`
- `d1f21a565c288ad7879ea2d8354a532011a8d9e7d10b7ec858d532c73740bff2` · 코드 · `.local/recovered-research-20261211/originals/v9n_defense_evidence.py`
- `e046fdc06bf1e2d90d1a60eeb8120b3770b3730fbad528db5a0d961ce4acd284` · 기록 · `.local/recovered-research-20261211/originals/v9n_results.txt`
- `3cfd3284870ce400e8ee8a16204bb33c85658ebfca374ceb2698ac95e5c7ef29` · 기록 · `.local/recovered-research-20261211/originals/v9o_results.txt`
- `4b809214d2b72056aa967191e09db49979931739c986e8213185fc6addbd2ad3` · 코드 · `.local/recovered-research-20261211/originals/v9o_volume_quality.py`
- `238a11a63f405514dcf5df35625617fa506c988562aa34ecfc7368299611fd7d` · 코드 · `.local/recovered-research-20261211/originals/v9p_joint_evidence.py`
- `7515039a90eb7bb572eb54845e8f196e6e1ff33f5ae8d9d86e2e592c63b282bc` · 기록 · `.local/recovered-research-20261211/originals/v9p_results.txt`
- `878c7ea77a19bf8cbf5ebc24974ee6e600438211cb518b0220dd5d64ab77a62c` · 코드 · `.local/recovered-research-20261211/originals/v9q_matched_evidence.py`
- `690d3118a9b85cb75aed3fdb6b7ed062bf3ac874bc2a5fb53217c91d73c0d6b1` · 기록 · `.local/recovered-research-20261211/originals/v9q_results.txt`
- `ce6f704e558ab199c1435b2a97da0b73adad9f7c8689c4eb8c75c062acc22a1c` · 코드 · `.local/recovered-research-20261211/originals/v9r_calibration.py`
- `e14912ba9fba08b7826e034ef9bc476a827a69c215d09794cb8209bddfffc6b8` · 기록 · `.local/recovered-research-20261211/originals/v9r_results.txt`
- `d9c733f074778596e9e20efa5522b45fe8c8b0a48fe7ed347e6df2a2ccbbba9f` · 코드 · `.local/recovered-research-20261211/originals/v9s_rarity.py`
- `214476ed6d5bd635a130c2d2e2fea39f4e5d636225b049d2bf8834e2c1cd61bd` · 기록 · `.local/recovered-research-20261211/originals/v9s_results.txt`
- `9a33dd5509d1330a586e31b97f6648a8ad7df0cf4ede288d442bcaee288ac751` · 코드 · `.local/recovered-research-20261211/originals/v9t_level_rarity.py`
- `87ca63fa70aac3e2294b77f13e709f1547a30d6a448984df23d70bc7be2c1c70` · 기록 · `.local/recovered-research-20261211/originals/v9t_results.txt`
- `f89b435ca58b0d3b229d7bae0c89983cb645afe4fc6dbc506bdd201904a7df89` · 기록 · `.local/recovered-research-20261211/originals/v9u_results.txt`
- `ae6b8e148c4306b9ecf3ac210f1377f036cac077c2dec1028abc9c7c0a857c86` · 코드 · `.local/recovered-research-20261211/originals/v9u_route_levels.py`
- `9980d0054a0b0a53b6d38ba9d3cce6fe3a2714fb6a35f48733e846b14fcce56e` · 코드 · `.local/recovered-research-20261211/originals/v9v_information.py`
- `cbc12237596050e6aee85194fe0b7c303b2a337083b808c54af20d24dfe1e311` · 기록 · `.local/recovered-research-20261211/originals/v9v_results.txt`
- `36e7778ee33eae95ee31ddf52f9e00db249446b790bdefedf873a80174b92de8` · 코드 · `.local/recovered-research-20261211/originals/v9w_logic.py`
- `094e858a0f6060b9792fe65eebcf6c0cb21df06da983ad430fe6fb3f725511b8` · 기록 · `.local/recovered-research-20261211/originals/v9w_results.txt`
- `65c739e2679d03b9cfc2f31823dd1e83970abce5b1d7568d73367ae71f16ea2b` · 코드 · `.local/recovered-research-20261211/originals/v9x_reference.py`
- `47b3639750bba0e39d3671f94f1c23e13d181348a3315d8afbd4cd7f13c51463` · 기록 · `.local/recovered-research-20261211/originals/v9x_results.txt`
- `bbca48cfca926e243caa0592e4e021a2ce9914834fcd0709dadfec2eff593f16` · 문서 · `.local/recovered-research-20261211/README_RECOVERY.md`
- `6ac53b16ddc52b177cfbb932bbbc638b16de6865b28d0f590b308c2d68d00a29` · 기록 · `.local/recovered-research-20261211/SHA256SUMS.txt`
- `1af154165f2bf6adf8c75c965bb290df02604925dc8278994be8bb45fbda8e06` · manifest·진단 결과 · `.local/v13-aug23/20260816.json`
- `095bbd1f06af8539be8f0889b26f4e39a1c95a380ac666ef6d55b40992f357cc` · 세이브 복제본 · `.local/v13-aug23/20260820-copy.fm`
- `681d971dcf11455449c497d056071791fb436162a75ea4483e8d2718f1daa594` · manifest·진단 결과 · `.local/v13-aug23/20260820.json`
- `a84ac15dd3d2268e1936a9b194c232a877f0979b6254dd268b86586df740aadb` · 세이브 복제본 · `.local/v13-aug23/20260821-copy.fm`
- `b0682bef6460f81ab48dbb5d9bba3cad82785c8bad89fced3e53e5adc2d36e28` · manifest·진단 결과 · `.local/v13-aug23/20260821.json`
- `b5cf17e4fdfeba684f2121ae9e9621ee2896fde7c7429159fd282111ae642f60` · 세이브 복제본 · `.local/v13-aug23/20260822-copy.fm`
- `96ca3326bbdad2851028750ba76cd02d34b922201cfb2f7302edc12c4f7d66ed` · manifest·진단 결과 · `.local/v13-aug23/20260822.json`
- `4942f3ae97d78bdf3b3c7e6c8416e7b3954716c3e53233426a988c33ba72bfdf` · 세이브 복제본 · `.local/v13-aug23/20260823-copy.fm`
- `367239b9fe25bdfc611e1c7f17adec987e9e79b59b5814c5ee5ea5ca55c820e6` · manifest·진단 결과 · `.local/v13-aug23/20260823.json`
- `f55312c40d4583c1c7433bb687e655b2338ebe91cb1048dcea35ae89c8887ad6` · 코드 · `.local/v13-aug23/compare.py`
- `a9d08124fbeee0c4e2731484bfb283196ec5380b00e9833503f6ec47f6b3650a` · manifest·진단 결과 · `.local/v13-aug23/comparison.json`
- `74079e29f2ffe898eb57901d13cdc99328612d5ed9d703a94c3578a096ae6e10` · manifest·진단 결과 · `.local/v13-aug23/manifest.json`
- `edc5693857b3b8b1a9f555f27898bef7dca34e9313f8bc8ab1b6ccc91868fe7e` · 코드 · `.local/v13-aug23/read_checkpoints.py`
- `cd0694f458032d80b5b50cc0ba54b0107ec12bcfd20c067f9e740ac2af6ae7d7` · 문서 · `.local/v13-aug23/RESULT.md`
- `09c10cc189543ba9c5e51f31b698c613221b9a429c2b16c747b42cce910a6aff` · 세이브 복제본 · `.local/v13-initial/20260713-copy.fm`
- `1e21b8fe2675459860b3f1dcce4b6db8abe4eff4d75576c0d043cf3144fe0c28` · manifest·진단 결과 · `.local/v13-initial/calendar-raw-diagnostic.json`
- `745269de0c344823f66742e23ba8e7f038ad24c9ea0c48ac6f875c3ab445c3f2` · manifest·진단 결과 · `.local/v13-initial/candidate-only.json`
- `02be4a3ec6eeaa50f1ede72333addb96f299bdec995d509d125ba5b95e45363b` · manifest·진단 결과 · `.local/v13-initial/field-checks.json`
- `b4635984c1e4ebc27f962afc98c14cd583576f78925bc4ed0f2c229050ea92b9` · manifest·진단 결과 · `.local/v13-initial/manifest.json`
- `5db6bd4aa8325221ac66a560b43796dbfb3ecc12afd0a365b7bdb223f905dbb0` · manifest·진단 결과 · `.local/v13-initial/probe.json`
- `30de0dafab4b16dcf1b4583ca4c9bf9959287b39f26de046f6c54446a60f6b81` · 코드 · `.local/v13-initial/probe.py`
- `5033abe378925320611f3652053b2585bbf039f7f45eb77991026af587ab3c8e` · 문서 · `.local/v13-initial/RESULT.md`
- `63a049b9c5cd7096142360a2f8c13927b205542d1031918153f3ef5bd9938237` · 세이브 복제본 · `.local/v13-month01/20260825-copy.fm`
- `c387d1ef71a122368dd637dd84a09dd481fac1ee30ef050377aceb9c49f4e434` · manifest·진단 결과 · `.local/v13-month01/20260825.json`
- `a8d03571dcdd19e9bc29359e31f4110d859237254e46f43784edd1ee1b3e971a` · 세이브 복제본 · `.local/v13-month01/20260828-copy.fm`
- `75b2331d418035cc394e19b99238a76ae05fb48466dea9942cc5aa56c279ed28` · manifest·진단 결과 · `.local/v13-month01/20260828.json`
- `af118a43ed6f2600679b358e49ff3868841884ac7a4caad9f46fe10bff2ec043` · 세이브 복제본 · `.local/v13-month01/20260831-copy.fm`
- `ab54158dab36e1020a6f945e75f4c0b80aafb521592dbd6e31ecde39393a7c4d` · manifest·진단 결과 · `.local/v13-month01/20260831.json`
- `d12096327be9dda1fb0bae0e249657ae75a5cf3b7eba41af8abe9a2438685d3b` · 세이브 복제본 · `.local/v13-month01/20260901-copy.fm`
- `363b19f296df1ea1338bb14f69131c9b0dde9c8882711971fa4776d02a274def` · manifest·진단 결과 · `.local/v13-month01/20260901.json`
- `453c62a667d81cc3e1d3d4ef199c764c9819fe7b0922d5c37273f5cef85b840e` · 코드 · `.local/v13-month01/check_context.py`
- `831b20bb6eb2d9f2033c4feb622993f3d391f79cef1ceece47c584ba9eb9b252` · 코드 · `.local/v13-month01/check_missing.py`
- `ecec28471b06fd25facb31e71eb4da9b5d5ef64a1570ff28ad9fe98b29e990c3` · 코드 · `.local/v13-month01/compare_month.py`
- `88013f7fa3861da1b00e33d37b75edaa246e7eac96d7b7377fa8a5163b993d21` · manifest·진단 결과 · `.local/v13-month01/comparison.json`
- `7bcd6b89aa1c0d3289a4a26433f763629dd825882e2d312f899763781acb7817` · manifest·진단 결과 · `.local/v13-month01/manifest.json`
- `3223be4e86cd82c964e3bfdc2681ed58ba4103c043a5ad85a5724a2ec7270a5a` · manifest·진단 결과 · `.local/v13-month01/missing_report_keys.json`
- `edc5693857b3b8b1a9f555f27898bef7dca34e9313f8bc8ab1b6ccc91868fe7e` · 코드 · `.local/v13-month01/read_checkpoints.py`
- `a34c0daa25dd2ccfb9a72b7f1e62a702108bd31fa48c2f65f62593361d722d33` · 문서 · `.local/v13-month01/RESULT.md`
- `565ab07e65a8fa55d1cdfa6427af14528e22f0a1353ebdbf1ff83ae6604e5950` · manifest·진단 결과 · `.local/v13-opening/20260713.json`
- `1aa7ac7267ddf2296d7da3fb93e64fb1349cee937945beb54f19f5af3c376f2e` · 세이브 복제본 · `.local/v13-opening/20260813-copy.fm`
- `6f0ca82d4dca24c48975008bfd5c49901372ef69a93f7c62e3ac9b206097d649` · manifest·진단 결과 · `.local/v13-opening/20260813.json`
- `fd5e128cf71f09517b9b0c0bb8053e38d11fcfd808fb7307dbe610ae2bfa9b66` · 세이브 복제본 · `.local/v13-opening/20260815-copy.fm`
- `c4287234ca16eebef0ce160ee505ee6a72e95ec260a93b334bf850ec59866189` · manifest·진단 결과 · `.local/v13-opening/20260815.json`
- `acec22f17b8d89f558960fbb1bf3cbc082b97c764759a2a8e115eee83f6808f9` · 세이브 복제본 · `.local/v13-opening/20260816-copy.fm`
- `a53b90199e1be9475b8aef2cdfb1ac2d0737d6e5db05972ea7cfa3d96394298d` · manifest·진단 결과 · `.local/v13-opening/20260816.json`
- `83c0ad7bdcffd635da33879493733c56c9ce4bf3008f5372c5ceee1e91511b84` · 세이브 복제본 · `.local/v13-opening/20260818-copy.fm`
- `2e4f12bf0fb1c40a3d5fea4546e64b3490a10f42a7d90bdd10e42f74e47f2f64` · manifest·진단 결과 · `.local/v13-opening/20260818-followup.json`
- `e507991ca953f0c80135cf0877f66dc2da711ed61ba6005468ea94d2f6d125cc` · manifest·진단 결과 · `.local/v13-opening/20260818.json`
- `4c32bc05b3339b6923255fc15fac2ad2d6902b853d446cc69b8e2053300f3ec7` · manifest·진단 결과 · `.local/v13-opening/all-league-schedules.json`
- `8dc3a581b19fe2a67f665565d7fb32f3a031b1b211b8d5f9197d908f94f9d58b` · manifest·진단 결과 · `.local/v13-opening/cohort-details.json`
- `12898ebf019f1e65b26a4868fc618ecf10207ece2bb475969f305c29c495a747` · 코드 · `.local/v13-opening/cohort_audit.py`
- `19963a8f1a800ea541e89572aa9a271a6ab7aaf20dacc38bb5d38e8c03b73e50` · 코드 · `.local/v13-opening/compare_opening.py`
- `e53e306e0d41d2bb028a45f3a1ecc8616834fdfa8118af41db71efa823471441` · 코드 · `.local/v13-opening/compare_sources.py`
- `018ca3f28c4364a5bd6a98feab4e3e549e56849ecdf777beb531decddf082113` · manifest·진단 결과 · `.local/v13-opening/comparison.json`
- `1c3892057443069b4b3e72363699797bb2a10ffeba94564156327fe1a2f9e6b4` · 코드 · `.local/v13-opening/diagnose_history.py`
- `68af94a3219a10473e0646b38f53dd9a610d2b1acd47ca15cd97431acc054ebd` · 입력·원장·추출 표 · `.local/v13-opening/england-schedule-changes.csv`
- `ddbdf4a59f34dba0f613b2501c3220bd16bc457af925ed4fd97dbf57da90eada` · 코드 · `.local/v13-opening/inspect_opening.py`
- `82e09bef9e05caf949a357edb3946a7d0187cf94f219943c1cb187ebfc3b1002` · manifest·진단 결과 · `.local/v13-opening/manifest.json`
- `faafd300ed90e31dfface6a453b3f4ed25b5b010f78ba9210aaccb0a45c01b3c` · manifest·진단 결과 · `.local/v13-opening/raw-history-diagnostic.json`
- `589e2eb2093ee42dd6785b23ac05a4108f189e825b123ab65b105ce35129028f` · 문서 · `.local/v13-opening/RESULT.md`
- `0dcc0777d57150b37d6876b7f447b94dfdf92495071557352305ef72f7841515` · 코드 · `.local/v13-opening/schedule_history.py`
- `623e9c36a0991f5da8e3432828d33701b978ce9721a43aeb90eac5467672b186` · manifest·진단 결과 · `.local/v13-opening/season-team-differences.json`
- `5144e986fac5243fc51d20eff0599b9d4cad33214155d2b7e8d5d40d8f9fdc92` · 문서 · `.local/v13-opening/TECHNICAL_FOLLOWUP.md`
- `680d185cb3d025e9ee54d7d8c1889f246f65a0afccf8c36d691b93f1e36d4bcd` · 입력·원장·추출 표 · `.local/v13-opening/v13-schedule-history.csv`
- `9523200567aa12c50a0895f57b8d9358b25cf1588e06cd89669cc300746944a4` · 코드 · `.local/v13-opening/verify_aug18.py`
- `e34338b0901b016fedadae5aebee30ad344101322af33121f4ebe5310459b579` · manifest·진단 결과 · `.local/v13-parser-272/exeter-experimental.json`
- `cee5ac6d4648de84cf5bb697f8f1049c69ca7dc726dc556a4fff0ee6cd98c887` · manifest·진단 결과 · `.local/v13-parser-272/exeter-original.json`
- `6b493956591974396b34d593d84c94779bf363d13fbf7426e19982acc1a4596f` · manifest·진단 결과 · `.local/v13-parser-272/integrity-details.json`
- `5fb0c1d927a44e5f5d7d496c9956b437a357a2aee2398e40b26e9e4fcf0faf04` · 코드 · `.local/v13-parser-272/regression.py`
- `0ec6a3965a33935a5a2cb27ffd2d3c73b8f3b76a2c6944807867222ffc549ee8` · 문서 · `.local/v13-parser-272/RESULT.md`
- `124a22fbfe3f344e52397d7abdc94611bd0520c1da918de2f9bb726a38014ac6` · 코드 · `.local/v13-parser-272/test_layout.py`
- `acbfbb34df94aaa9114a0a1aa3e5000e518f1901ebcd3a1c9f3eec7396315daf` · manifest·진단 결과 · `.local/v13-parser-272/ui-opening-baseline.json`
- `4fdc49508349cb82bf47abb7847909990af24b423b8424a400aa9264d0676457` · manifest·진단 결과 · `.local/v13-parser-272/v13.json`
- `11c8047fb3556b10a4bbc2c1dea909617aa91ca9edab1244ab56218d41d027e1` · 코드 · `.local/v13-parser-272/verify_results.py`
- `b77d8949601d2756203c8ed863aea0180190cee37be2a05bfe85c4fa580470ab` · 코드 · `.local/v13-parser-272/verify_ui_baseline.py`

## 공유용 보존 계획

연구 스크립트와 정제된 집계 결과는 작성권·재배포 허용과 비밀·개인정보 검사를 통과한 파일만 별도 승인 목록으로 관리한다. 데이터셋이나 실제 저장 상태에 의존하는 검증은 해시와 접근 절차를 연결한다. 실제 축구 CSV, FM 세이브, 선수 단위 파생 자료와 재배포 불명 자료의 바이트는 이 브랜치에 포함하지 않는다.

## V13 후속 연구 기록 및 산출물

연구 기준 HEAD `56e6035ea889301b88f8e2e8aa739b23195d57b2`. Python 3.12.14, PowerShell 7, 기존 격리 fmsave 0.18.0 및 Core 소스/기존 DLL. 연구 원본과 선수별 추출 자료는 Git에서 제외한 경로에 보존한다. 아래 목록에는 로컬 연구 결과와 재현 방법을 확인할 수 있는 기록의 위치를 정리했다. 해당 파일의 공개는 별도 승인이 필요하다.

| 연구 | 로컬 기록 | 범위 |
|---|---|---|
| V13 준비 | `.local/v13-mvp-preparation/RESULT.md` | 선수 참조, 위치 후보, 모집단 및 CA 탐색 |
| V13 후속 | `.local/v13-mvp-next/RESULT.md` | 반월 누계 차분, 미검증 자료의 진단 입력 형식 및 합성 프로토타입 13개 검사 |
| 분류와 Core 차단 | `.local/v13-play/RESULT.md` | 이전 프로토타입 13개 재실행, Core 기존 33개, 신규 연구·Provider 검사 11개. 총 57개 통과 |
| 시각·시즌·장부 | `.local/v13-play2/RESULT.md` | 교체·퇴장 후보, 시즌 전환, 입력 변환 및 합성 장부 14개, 연구 검증 5개. 총 19개 통과 |
| 후속 회귀 및 G1-C 준비 | `.local/v13-play3/RESULT.md` | 입력 변환·합성 장부 19개(이전 검사 14개 재실행 및 신규 5개), G1-C 증거 준비 신규 3개. 총 22개 통과 |

각 단계의 검사 수에는 이전 검사의 재실행이 포함된다. 따라서 단계별 통과 수를 합산해 전체 고유 테스트 수로 계산할 수 없다. 공개 검토 대상은 선수 식별 정보를 제외한 집계 결과, 연구 방법, 오류와 검증의 한계, 정책 상태, 파일 지문 및 로컬 상대 경로다. 원본 세이브, 선수별 자료, 추출 바이트, UI 캡처, 타사 파서·자산, 개인 경로는 공유 승인 없이 반입하지 않는다.

로컬 결과 문서의 SHA-256
- `7e95721773cd18497a663d4123264fd04e171b8460ea3121427e304687ae5404` · `.local/v13-mvp-preparation/RESULT.md`
- `d38ae77d5d5c5efcd37d0324d1f6712315cff74f620fd256df82ee86fb322f9d` · `.local/v13-mvp-next/RESULT.md`
- `e15bb5eb3745ea2216ae5d6b665877946de0e850f9c1cccfd0b4cb6199d8b0c6` · `.local/v13-play/RESULT.md`
- `6618f0cc34c6c9fcc3cd0b629cda8b9a7e67d014492cda17c7a7c298b7a7eac5` · `.local/v13-play2/RESULT.md`
- `950d6331a74ce56cedc9b96f06c27cf9b6603426b6c0521aa5c01708a13d7893` · `.local/v13-play3/RESULT.md`

### 전체 시즌 및 통합 후보 후속 기록

| 연구 | 공개 검토 범위 |
|---|---|
| V13 전체 시즌 | 저장본 30개와 갱신 직후 추가 1개, 정규 리그 누계 대사, 수집 주기별 보고서 및 대표군 분류 가능률 비교 |
| 시즌 갱신 | 종료·중간·갱신 후의 누계와 이력 대사 및 출처별 보존, 미확인 자료 격리 |
| 오프라인 안전 기능 | 독립 검토 결함 수정, 공식 작업 트리 반영 후 Provider·Core·합성 장부 85개 검사 |
| G1-C 준비 | 별도 격리 읽기 전용 계약과 합성 테스트, 실제 런타임 검증 미완료 |

원본과 선수별 자료, 비공개 진단 DB 및 테스트 로그는 별도 로컬 보관 대상으로 유지한다. 위 검사 수는 기존 검사의 재실행을 포함한다.
