import { Stack, Title } from '@mantine/core';
import { useQuery } from '@tanstack/react-query';
import { useApi } from '../../contexts/ApiContext';
import { useUserState } from '../../states/UserState';
import { ManufacturerPartTable } from '../../tables/purchasing/ManufacturerPartTable';
import { SupplierPartTable } from '../../tables/purchasing/SupplierPartTable';

/** Company sourcing sections are gated by authenticated collection OPTIONS contracts. */
export default function Task15CompanySourcingPanels({
  companyId,
  isManufacturer,
  isSupplier
}: {
  companyId: number;
  isManufacturer: boolean;
  isSupplier: boolean;
}) {
  const api = useApi();
  const user = useUserState();
  const manufacturerOptions = useQuery({
    queryKey: ['task15', 'manufacturerpart', 'options', user.user?.pk],
    queryFn: async () => (await api.options('/api/company/part/manufacturer/')).data?.actions ?? {},
    retry: false,
    refetchOnMount: 'always',
    enabled: isManufacturer && !!user.user?.pk
  });
  const supplierOptions = useQuery({
    queryKey: ['task15', 'supplierpart', 'options', user.user?.pk],
    queryFn: async () => (await api.options('/api/company/part/')).data?.actions ?? {},
    retry: false,
    refetchOnMount: 'always',
    enabled: isSupplier && !!user.user?.pk
  });

  return (
    <Stack gap="md" data-testid="task15-company-sourcing">
      {isManufacturer && manufacturerOptions.isSuccess && !manufacturerOptions.isFetching && !!manufacturerOptions.data?.GET && (
        <Stack gap="xs">
          <Title order={3}>Manufacturer Parts</Title>
          <ManufacturerPartTable manufacturerId={companyId} />
        </Stack>
      )}
      {isSupplier && supplierOptions.isSuccess && !supplierOptions.isFetching && !!supplierOptions.data?.GET && (
        <Stack gap="xs">
          <Title order={3}>Supplier Parts</Title>
          <SupplierPartTable supplierId={companyId} />
        </Stack>
      )}
    </Stack>
  );
}
